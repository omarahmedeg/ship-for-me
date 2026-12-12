using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Payments.Contracts;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Services;

/// <summary>Back-office views over the ledger, including the reconciliation check finance relies on.</summary>
public sealed class FinanceService(PaymentsDb db)
{
    public async Task<FinanceSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var sums = await db.LedgerEntries.AsNoTracking()
            .GroupBy(e => new
            {
                e.Currency,
                Kind = e.Account.StartsWith("escrow:") ? "escrow"
                     : e.Account.StartsWith("wallet:") ? "wallet"
                     : e.Account
            })
            .Select(g => new { g.Key.Currency, g.Key.Kind, Sum = g.Sum(e => e.Amount) })
            .ToListAsync(ct);

        var held = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Held)
            .GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Sum = g.Sum(p => p.ItemPrice + p.Reward + p.ServiceFee) })
            .ToDictionaryAsync(x => x.Currency, x => x.Sum, ct);

        var currencies = sums.Select(s => s.Currency).Union(held.Keys).Distinct().Order().ToList();
        decimal Get(string c, string kind) => sums.FirstOrDefault(s => s.Currency == c && s.Kind == kind)?.Sum ?? 0m;

        var rows = currencies.Select(c =>
        {
            var escrow = Get(c, "escrow");
            return new CurrencyFinanceDto(c, Get(c, Accounts.PlatformRevenue), escrow, Get(c, "wallet"),
                Get(c, Accounts.PayoutsPending), escrow - held.GetValueOrDefault(c));
        }).ToList();

        return new FinanceSummaryDto(rows, rows.All(r => r.Imbalance == 0m));
    }

    public async Task<IReadOnlyList<LedgerEntryDto>> OrderLedgerAsync(Guid orderId, CancellationToken ct) =>
        await db.LedgerEntries.AsNoTracking()
            .Join(db.LedgerTransactions.Where(t => t.OrderId == orderId), e => e.TransactionId, t => t.Id,
                (e, t) => new { e, t })
            .OrderBy(x => x.t.CreatedAt)
            .Select(x => new LedgerEntryDto(x.t.Reference, x.t.Type, x.e.Account, x.e.Amount, x.e.Currency, x.t.CreatedAt))
            .ToListAsync(ct);

    public async Task<PagedResult<PaymentDto>> ListAsync(string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Payments.AsNoTracking().AsQueryable();
        if (Enum.TryParse<PaymentStatus>(status, true, out var s)) query = query.Where(p => p.Status == s);
        return await query.OrderByDescending(p => p.UpdatedAt).ToPagedAsync(p => PaymentService.ToDto(p, false), page, pageSize, ct);
    }
}
