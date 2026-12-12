using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Payments;
using ShipForMe.Contracts.Streams;
using ShipForMe.Payments.Contracts;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Services;

/// <summary>Traveler earnings: wallet balances and the payout workflow (manual approval by default).</summary>
public sealed class WalletService(
    PaymentsDb db, LedgerService ledger, IPublishEndpoint bus, IDistributedLock locks, IRiskScoreStore risk,
    IDataProtectionProvider dataProtection, IOptions<PaymentsOptions> options, IAuditLog audit, IFraudSignals fraud,
    IAnalytics analytics, TimeProvider clock)
{
    private readonly PaymentsOptions _o = options.Value;
    private readonly IDataProtector _protector = dataProtection.CreateProtector("payments.payout-destination.v1");
    private static readonly PayoutStatus[] OpenStatuses = [PayoutStatus.ReviewRequired, PayoutStatus.Requested, PayoutStatus.Approved];

    // ---------------------------------------------------------------- wallet

    public async Task<WalletDto> GetAsync(Guid userId, CancellationToken ct)
    {
        var available = await ledger.BalancesAsync(Accounts.Wallet(userId), ct);

        var pending = await db.Payments.AsNoTracking()
            .Where(p => p.TravelerId == userId && p.Status == PaymentStatus.Held)
            .GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Sum = g.Sum(p => p.ItemPrice + p.Reward - p.TravelerCommission) })
            .ToDictionaryAsync(x => x.Currency, x => x.Sum, ct);

        var inPayout = await db.Payouts.AsNoTracking()
            .Where(p => p.UserId == userId && OpenStatuses.Contains(p.Status))
            .GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Currency, x => x.Sum, ct);

        var currencies = available.Keys.Union(pending.Keys).Union(inPayout.Keys).Order().ToList();
        var balances = currencies.Select(c => new WalletBalanceDto(
            c, available.GetValueOrDefault(c), pending.GetValueOrDefault(c), inPayout.GetValueOrDefault(c))).ToList();
        return new WalletDto(balances);
    }

    public async Task<PagedResult<WalletTransactionDto>> TransactionsAsync(Guid userId, int? page, int? pageSize, CancellationToken ct)
    {
        var account = Accounts.Wallet(userId);
        var query = db.LedgerEntries.AsNoTracking()
            .Where(e => e.Account == account)
            .Join(db.LedgerTransactions, e => e.TransactionId, t => t.Id,
                (e, t) => new { e, t })
            .OrderByDescending(x => x.t.CreatedAt)
            .Select(x => new WalletTransactionDto(x.e.Id, x.t.Type, x.t.Reference, x.t.OrderId, x.e.Amount, x.e.Currency, x.t.CreatedAt));
        return await query.ToPagedAsync(page, pageSize, ct);
    }

    // ---------------------------------------------------------------- request a payout

    public async Task<PayoutDto> RequestPayoutAsync(Guid userId, RequestPayoutRequest req, CancellationToken ct)
    {
        var currency = req.Currency.ToUpperInvariant();
        if (!Currencies.Supported.Contains(currency)) throw AppException.BadRequest("unsupported_currency", "Unsupported currency.");
        if (req.Amount < _o.MinPayout)
            throw AppException.Unprocessable("below_minimum", $"The minimum payout is {_o.MinPayout:0.##} {currency}.");

        var state = await db.UserRisks.AsNoTracking().SingleOrDefaultAsync(u => u.UserId == userId, ct);
        if (state?.IsBlocked == true) throw AppException.Forbidden("Payouts are not available for this account.");
        if (state?.KycVerified != true)
            throw AppException.Unprocessable("kyc_required", "Verify your identity before requesting a payout.");

        var score = await risk.GetScoreAsync(userId);
        if (score >= _o.BlockRiskScore) throw AppException.Forbidden("Payouts are not available for this account. Please contact support.");

        // Serialise per user so two concurrent requests cannot both spend the same balance.
        await using var _ = await locks.AcquireAsync($"wallet:{userId}", TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(5));

        var open = await db.Payouts.CountAsync(p => p.UserId == userId && OpenStatuses.Contains(p.Status), ct);
        if (open >= _o.MaxOpenPayouts)
            throw AppException.Conflict("too_many_payouts", "You already have payouts waiting to be processed.");

        var balance = await ledger.BalanceAsync(Accounts.Wallet(userId), currency, ct);
        if (req.Amount > balance)
            throw AppException.Unprocessable("insufficient_funds", "Your available balance is lower than the requested amount.");

        var destination = req.Destination.Trim();
        var payout = Payout.Create(userId, req.Amount, currency, req.Method, _protector.Protect(destination), Mask(destination), score >= _o.PayoutReviewRiskScore);
        db.Payouts.Add(payout);

        await ledger.PostAsync($"payout-request:{payout.Id:N}", "payout_request", null, currency, ct,
            (Accounts.Wallet(userId), -req.Amount), (Accounts.PayoutsPending, req.Amount));

        fraud.Emit(FraudSignalTypes.PayoutRequested, userId, req.Amount, new() { ["method"] = req.Method, ["payoutId"] = payout.Id.ToString() });
        audit.Record("payout.requested", "payout", payout.Id.ToString(), new { req.Amount, currency, req.Method, review = payout.Status }, userId);
        analytics.Track("payout.requested", userId, amount: req.Amount, currency: currency);
        await bus.Publish(new PayoutStatusChanged(payout.Id, userId, payout.Amount, currency, payout.Status.ToString(), null), ct);

        await db.SaveChangesAsync(ct);
        return ToDto(payout);
    }

    public async Task<PagedResult<PayoutDto>> MineAsync(Guid userId, int? page, int? pageSize, CancellationToken ct) =>
        await db.Payouts.AsNoTracking().Where(p => p.UserId == userId)
            .OrderByDescending(p => p.CreatedAt).ToPagedAsync(ToDto, page, pageSize, ct);

    public async Task<PayoutDto> CancelAsync(Guid payoutId, Guid userId, CancellationToken ct)
    {
        var payout = await db.Payouts.SingleOrDefaultAsync(p => p.Id == payoutId && p.UserId == userId, ct)
                     ?? throw AppException.NotFound("Payout", payoutId);
        payout.CancelByUser(clock.GetUtcNow());
        await ReturnToWalletAsync(payout, "cancelled", ct);
        await PublishStatusAsync(payout, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(payout);
    }

    // ---------------------------------------------------------------- staff

    public async Task<PagedResult<PayoutDto>> AdminListAsync(string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Payouts.AsNoTracking().AsQueryable();
        if (Enum.TryParse<PayoutStatus>(status, true, out var s)) query = query.Where(p => p.Status == s);
        return await query.OrderBy(p => p.CreatedAt).ToPagedAsync(ToDto, page, pageSize, ct);
    }

    /// <summary>Staff need the real destination to pay. Every reveal is audited.</summary>
    public async Task<object> AdminRevealDestinationAsync(Guid payoutId, Guid adminId, CancellationToken ct)
    {
        var payout = await db.Payouts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == payoutId, ct)
                     ?? throw AppException.NotFound("Payout", payoutId);
        audit.Record("payout.destination_revealed", "payout", payoutId.ToString(), actorId: adminId);
        await db.SaveChangesAsync(ct);
        return new { payout.Id, payout.Method, Destination = _protector.Unprotect(payout.DestinationProtected) };
    }

    public async Task<PayoutDto> ApproveAsync(Guid payoutId, Guid adminId, CancellationToken ct)
    {
        var payout = await LoadAsync(payoutId, ct);
        payout.Approve(adminId, clock.GetUtcNow());
        audit.Record("payout.approved", "payout", payoutId.ToString(), actorId: adminId);
        await PublishStatusAsync(payout, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(payout);
    }

    public async Task<PayoutDto> MarkPaidAsync(Guid payoutId, Guid adminId, string reference, CancellationToken ct)
    {
        var payout = await LoadAsync(payoutId, ct);
        payout.MarkPaid(adminId, reference, clock.GetUtcNow());
        await ledger.PostAsync($"payout-paid:{payoutId:N}", "payout_paid", null, payout.Currency, ct,
            (Accounts.PayoutsPending, -payout.Amount), (Accounts.ExternalBank, payout.Amount));
        audit.Record("payout.paid", "payout", payoutId.ToString(), new { reference }, adminId);
        analytics.Track("payout.paid", payout.UserId, amount: payout.Amount, currency: payout.Currency);
        await PublishStatusAsync(payout, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(payout);
    }

    public async Task<PayoutDto> RejectAsync(Guid payoutId, Guid adminId, string reason, CancellationToken ct)
    {
        var payout = await LoadAsync(payoutId, ct);
        payout.Reject(adminId, reason, clock.GetUtcNow());
        await ReturnToWalletAsync(payout, "rejected", ct);
        audit.Record("payout.rejected", "payout", payoutId.ToString(), new { reason }, adminId);
        await PublishStatusAsync(payout, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(payout);
    }

    // ---------------------------------------------------------------- helpers

    private Task ReturnToWalletAsync(Payout payout, string why, CancellationToken ct) =>
        ledger.PostAsync($"payout-return:{payout.Id:N}", $"payout_{why}", null, payout.Currency, ct,
            (Accounts.PayoutsPending, -payout.Amount), (Accounts.Wallet(payout.UserId), payout.Amount));

    private async Task PublishStatusAsync(Payout payout, CancellationToken ct)
    {
        await bus.Publish(new PayoutStatusChanged(payout.Id, payout.UserId, payout.Amount, payout.Currency, payout.Status.ToString(), payout.Note), ct);
        await bus.Publish(new NotificationRequested(payout.UserId, $"payout.{payout.Status.ToString().ToLowerInvariant()}",
            new()
            {
                ["payoutId"] = payout.Id.ToString(),
                ["amount"] = payout.Amount.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
                ["currency"] = payout.Currency,
                ["note"] = payout.Note ?? ""
            }), ct);
    }

    private async Task<Payout> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Payouts.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw AppException.NotFound("Payout", id);

    private static string Mask(string destination)
    {
        var d = destination.Replace(" ", "");
        return d.Length <= 4 ? "****" : $"****{d[^4..]}";
    }

    internal static PayoutDto ToDto(Payout p) => new(
        p.Id, p.UserId, p.Amount, p.Currency, p.Status.ToString(), p.Method, p.DestinationHint,
        p.Note, p.ExternalReference, p.CreatedAt, p.ProcessedAt);
}
