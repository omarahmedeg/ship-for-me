using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Payments;
using ShipForMe.Contracts.Streams;
using ShipForMe.Contracts.Trust;
using ShipForMe.Payments.Contracts;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Services;

/// <summary>
/// Escrow lifecycle. Payments is the only service that moves money: it reacts to order and dispute events
/// and records everything in the double-entry ledger. All operations are idempotent.
/// </summary>
public sealed class PaymentService(
    PaymentsDb db, LedgerService ledger, IPaymentProvider provider, IPublishEndpoint bus, IOptions<PaymentsOptions> options,
    IRateLimiter limiter, IRiskScoreStore risk, IAuditLog audit, IFraudSignals fraud, IAnalytics analytics,
    TimeProvider clock, ILogger<PaymentService> logger)
{
    private readonly PaymentsOptions _o = options.Value;

    public QuoteDto Quote(decimal itemPrice, decimal reward, string currency)
    {
        var fees = FeeCalculator.Calculate(itemPrice, reward, _o.Fees);
        return new QuoteDto(itemPrice, reward, fees.ServiceFee, itemPrice + reward + fees.ServiceFee,
            fees.TravelerCommission, itemPrice + reward - fees.TravelerCommission, currency);
    }

    // ---------------------------------------------------------------- order created

    public async Task CreateForOrderAsync(OrderCreated m, CancellationToken ct)
    {
        if (await db.Payments.AnyAsync(p => p.OrderId == m.OrderId, ct)) return;
        var fees = FeeCalculator.Calculate(m.ItemPrice, m.Reward, _o.Fees);
        db.Payments.Add(Payment.Create(m.OrderId, m.RequesterId, m.TravelerId, m.Currency, m.ItemPrice, m.Reward, fees, m.PaymentDeadline));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { /* redelivery */ }
    }

    // ---------------------------------------------------------------- queries

    public async Task<PaymentDto> GetAsync(Guid orderId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var p = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == orderId, ct)
                ?? throw AppException.NotFound("Payment", orderId);
        if (!isStaff && userId != p.RequesterId && userId != p.TravelerId) throw AppException.NotFound("Payment", orderId);
        return ToDto(p, userId == p.TravelerId && !isStaff);
    }

    // ---------------------------------------------------------------- checkout

    public async Task<CheckoutDto> CheckoutAsync(Guid orderId, Guid userId, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.OrderId == orderId, ct)
                ?? throw AppException.NotFound("Payment", orderId);
        if (p.RequesterId != userId) throw AppException.NotFound("Payment", orderId);
        if (p.Status != PaymentStatus.Pending)
            throw AppException.Conflict("not_payable", p.Status == PaymentStatus.Held ? "This order is already paid." : $"This order can no longer be paid ({p.Status}).");
        if (clock.GetUtcNow() > p.Deadline)
            throw AppException.Conflict("payment_expired", "The payment window for this order has closed.");

        var state = await db.UserRisks.AsNoTracking().SingleOrDefaultAsync(u => u.UserId == userId, ct);
        if (state?.IsBlocked == true || await risk.GetScoreAsync(userId) >= _o.BlockRiskScore)
        {
            fraud.Emit(FraudSignalTypes.PaymentFailed, userId, p.Total, new() { ["orderId"] = orderId.ToString(), ["reason"] = "risk_blocked" });
            await db.SaveChangesAsync(ct);
            throw AppException.Forbidden("Payment is not available for this account. Please contact support.");
        }

        var attempts = await limiter.TryAcquireAsync($"checkout:{userId}", 20, TimeSpan.FromHours(1));
        if (!attempts.Allowed) throw AppException.TooManyRequests();

        if (p.ProviderPaymentId is null || p.ClientSecret is null)
        {
            var intent = await provider.CreateIntentAsync(p, ct);
            p.AttachIntent(provider.Name, intent.Id, intent.ClientSecret);
            await db.SaveChangesAsync(ct);
        }

        return new CheckoutDto(orderId, provider.Name, provider.PublishableKey, p.ClientSecret!, p.Total, p.Currency);
    }

    // ---------------------------------------------------------------- provider results (webhook or fake confirm)

    /// <summary>The card was charged: move the money into escrow. Caller saves.</summary>
    public async Task OnIntentSucceededAsync(string intentId, long amountReceivedMinor, string currency, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.ProviderPaymentId == intentId, ct);
        if (p is null)
        {
            logger.LogError("Charge succeeded for unknown payment intent {Intent}", intentId);
            return;
        }

        var expected = StripePaymentProvider.ToMinorUnits(p.Total);
        if (amountReceivedMinor != expected || !string.Equals(currency, p.Currency, StringComparison.OrdinalIgnoreCase))
        {
            // Never mark an under- or over-paid order as funded: surface it for finance to review.
            logger.LogError("Amount mismatch for order {Order}: expected {Expected} {Currency}, received {Received} {ReceivedCurrency}",
                p.OrderId, expected, p.Currency, amountReceivedMinor, currency);
            p.RecordFailure($"amount_mismatch:{amountReceivedMinor}{currency}");
            fraud.Emit(FraudSignalTypes.PaymentFailed, p.RequesterId, p.Total,
                new() { ["orderId"] = p.OrderId.ToString(), ["reason"] = "amount_mismatch" });
            await bus.Publish(new HoldOrderCommand(p.OrderId, "payment_amount_mismatch", "payments"), ct);
            return;
        }

        var now = clock.GetUtcNow();
        if (!p.MarkHeld(now)) return;

        await ledger.PostAsync($"capture:{p.OrderId:N}", "capture", p.OrderId, p.Currency, ct,
            (Accounts.ExternalPsp, -p.Total), (Accounts.Escrow(p.OrderId), p.Total));

        await bus.Publish(new FundsHeld(p.OrderId, p.Id, p.RequesterId, p.Total, p.Currency, now), ct);
        await bus.Publish(new NotificationRequested(p.RequesterId, "payment.received", Data(p)), ct);
        fraud.Emit(FraudSignalTypes.PaymentSucceeded, p.RequesterId, p.Total, new() { ["orderId"] = p.OrderId.ToString() });
        audit.Record("payment.held", "payment", p.OrderId.ToString(), new { p.Total, p.Currency });
        analytics.Track("payment.held", p.RequesterId, p.OrderId, p.Total, p.Currency);
    }

    public async Task OnIntentFailedAsync(string intentId, string? reason, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.ProviderPaymentId == intentId, ct);
        if (p is null || p.Status != PaymentStatus.Pending) return;

        p.RecordFailure(reason ?? "payment_failed");
        await bus.Publish(new FundsHoldFailed(p.OrderId, reason ?? "payment_failed"), ct);
        fraud.Emit(FraudSignalTypes.PaymentFailed, p.RequesterId, p.Total, new() { ["orderId"] = p.OrderId.ToString(), ["reason"] = reason ?? "payment_failed" });
    }

    public async Task OnChargebackAsync(string intentId, string reason, CancellationToken ct)
    {
        var p = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.ProviderPaymentId == intentId, ct);
        if (p is null) return;
        logger.LogWarning("Chargeback on order {Order}: {Reason}", p.OrderId, reason);
        fraud.Emit(FraudSignalTypes.PaymentFailed, p.RequesterId, p.Total, new() { ["orderId"] = p.OrderId.ToString(), ["reason"] = "chargeback" });
        await bus.Publish(new HoldOrderCommand(p.OrderId, $"chargeback:{reason}", "payments"), ct);
        audit.Record("payment.chargeback", "payment", p.OrderId.ToString(), new { reason });
    }

    // ---------------------------------------------------------------- release (delivery confirmed)

    public async Task ReleaseAsync(Guid orderId, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
        if (p is null || p.Status is PaymentStatus.Released) return;
        if (p.Status != PaymentStatus.Held)
        {
            logger.LogWarning("Order {Order} completed but its payment is {Status}; nothing to release", orderId, p.Status);
            return;
        }

        var now = clock.GetUtcNow();
        p.Release(now);
        await ledger.PostAsync($"release:{orderId:N}", "release", orderId, p.Currency, ct,
            (Accounts.Escrow(orderId), -p.Total),
            (Accounts.Wallet(p.TravelerId), p.TravelerNet),
            (Accounts.PlatformRevenue, p.PlatformRevenue));

        await bus.Publish(new EscrowReleased(orderId, p.TravelerId, p.TravelerNet, p.PlatformRevenue, p.Currency, now), ct);
        await bus.Publish(new NotificationRequested(p.TravelerId, "payment.released", Data(p, ("amount", Fmt(p.TravelerNet)))), ct);
        audit.Record("payment.released", "payment", orderId.ToString(), new { p.TravelerNet, p.PlatformRevenue });
        analytics.Track("payment.released", p.TravelerId, orderId, p.PlatformRevenue, p.Currency, new() { ["kind"] = "platform_revenue" });
    }

    // ---------------------------------------------------------------- refund (cancellation or dispute)

    /// <summary>Full refund of a funded order, or cancellation of the unpaid payment intent.</summary>
    public async Task RefundOrCancelAsync(Guid orderId, string reason, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
        if (p is null) return;

        if (p.Status == PaymentStatus.Pending)
        {
            if (p.ProviderPaymentId is not null) await provider.CancelIntentAsync(p.ProviderPaymentId, ct);
            p.Cancel();
            return;
        }
        if (p.Status != PaymentStatus.Held) return;

        await RefundProviderAsync(p, p.Total, $"refund:{orderId:N}", ct);
        var now = clock.GetUtcNow();
        p.Refund(now);
        await ledger.PostAsync($"refund:{orderId:N}", "refund", orderId, p.Currency, ct,
            (Accounts.Escrow(orderId), -p.Total), (Accounts.ExternalPsp, p.Total));

        await bus.Publish(new PaymentRefunded(orderId, p.RequesterId, p.Total, p.Currency, now), ct);
        await bus.Publish(new NotificationRequested(p.RequesterId, "payment.refunded", Data(p, ("amount", Fmt(p.Total)), ("reason", reason))), ct);
        audit.Record("payment.refunded", "payment", orderId.ToString(), new { p.Total, reason });
    }

    // ---------------------------------------------------------------- dispute settlement

    public async Task SettleDisputeAsync(DisputeResolved m, CancellationToken ct)
    {
        var p = await db.Payments.SingleOrDefaultAsync(x => x.OrderId == m.OrderId, ct);
        if (p is null || p.Status != PaymentStatus.Held) return; // never funded, or already settled

        var now = clock.GetUtcNow();
        switch (m.Resolution)
        {
            case DisputeResolutions.ReleaseToTraveler:
                await ReleaseAsync(m.OrderId, ct);
                break;

            case DisputeResolutions.RefundRequester:
                await RefundOrCancelAsync(m.OrderId, "dispute_resolved", ct);
                break;

            case DisputeResolutions.Split:
                var split = p.Split(m.RefundAmount ?? 0m, now);
                if (split.Refund > 0) await RefundProviderAsync(p, split.Refund, $"dispute-refund:{m.DisputeId:N}", ct);
                await ledger.PostAsync($"dispute:{m.DisputeId:N}", "dispute_split", m.OrderId, p.Currency, ct,
                    (Accounts.Escrow(m.OrderId), -p.Total),
                    (Accounts.ExternalPsp, split.Refund),
                    (Accounts.Wallet(p.TravelerId), split.TravelerNet),
                    (Accounts.PlatformRevenue, split.PlatformRevenue));

                if (split.Refund > 0)
                    await bus.Publish(new PaymentRefunded(m.OrderId, p.RequesterId, split.Refund, p.Currency, now), ct);
                await bus.Publish(new EscrowReleased(m.OrderId, p.TravelerId, split.TravelerNet, split.PlatformRevenue, p.Currency, now), ct);
                await bus.Publish(new NotificationRequested(p.TravelerId, "payment.released", Data(p, ("amount", Fmt(split.TravelerNet)))), ct);
                break;

            default:
                logger.LogError("Unknown dispute resolution {Resolution} for order {Order}", m.Resolution, m.OrderId);
                return;
        }
        audit.Record("payment.dispute_settled", "payment", m.OrderId.ToString(), new { m.Resolution, m.RefundAmount });
    }

    // ---------------------------------------------------------------- helpers

    private async Task RefundProviderAsync(Payment p, decimal amount, string idempotencyKey, CancellationToken ct)
    {
        if (p.ProviderPaymentId is null) throw new InvalidOperationException($"Payment {p.OrderId} has no provider reference.");
        await provider.RefundAsync(p.ProviderPaymentId, amount, p.Currency, idempotencyKey, ct);
    }

    internal static PaymentDto ToDto(Payment p, bool travelerView) => new(
        p.OrderId, p.Status.ToString(), p.Currency, p.ItemPrice, p.Reward, p.ServiceFee, p.Total,
        travelerView ? p.TravelerCommission : null, travelerView ? p.TravelerNet : null,
        p.RefundedAmount, p.Deadline, p.HeldAt, p.SettledAt, p.LastError);

    private static string Fmt(decimal v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private static Dictionary<string, string> Data(Payment p, params (string Key, string Value)[] extra)
    {
        var d = new Dictionary<string, string>
        {
            ["orderId"] = p.OrderId.ToString(),
            ["amount"] = Fmt(p.Total),
            ["currency"] = p.Currency
        };
        foreach (var (k, v) in extra) d[k] = v;
        return d;
    }
}
