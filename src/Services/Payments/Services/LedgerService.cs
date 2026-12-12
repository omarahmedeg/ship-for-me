using Microsoft.EntityFrameworkCore;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Services;

/// <summary>Posts balanced, idempotent ledger transactions and answers balance questions.</summary>
public sealed class LedgerService(PaymentsDb db)
{
    /// <summary>Returns false when a transaction with this reference was already posted (safe redelivery).</summary>
    public async Task<bool> PostAsync(
        string reference, string type, Guid? orderId, string currency, CancellationToken ct,
        params (string Account, decimal Amount)[] entries)
    {
        if (await db.LedgerTransactions.AnyAsync(t => t.Reference == reference, ct)) return false;
        db.LedgerTransactions.Add(new LedgerTransaction(reference, type, orderId, currency, entries));
        return true;
    }

    public async Task<decimal> BalanceAsync(string account, string currency, CancellationToken ct) =>
        await db.LedgerEntries.Where(e => e.Account == account && e.Currency == currency).SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

    public async Task<Dictionary<string, decimal>> BalancesAsync(string account, CancellationToken ct) =>
        await db.LedgerEntries.Where(e => e.Account == account)
            .GroupBy(e => e.Currency)
            .Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
}
