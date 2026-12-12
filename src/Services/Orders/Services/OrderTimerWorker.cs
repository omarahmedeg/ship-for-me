using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Orders;
using ShipForMe.Orders.Data;

namespace ShipForMe.Orders.Services;

/// <summary>
/// Drives the time-based transitions (a durable DB poll instead of an in-memory scheduler, so a restart loses nothing):
/// unpaid orders expire, delivered orders auto-confirm after 72h, and funded orders nobody acts on are refunded.
/// Each order is processed in its own scope; the xmin concurrency token makes replicas safe.
/// </summary>
public sealed class OrderTimerWorker(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration config, ILogger<OrderTimerWorker> logger) : BackgroundService
{
    private readonly int _staleDays = config.GetValue("Orders:FundedStaleDays", 21);
    private readonly TimeSpan _interval = TimeSpan.FromSeconds(config.GetValue("Orders:TimerIntervalSeconds", 30));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Order timer run failed"); }

            await Task.Delay(_interval, stoppingToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        List<Guid> unpaid, delivered, stale;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrdersDb>();
            unpaid = await db.Orders.AsNoTracking()
                .Where(o => o.Status == OrderStatuses.AwaitingPayment && o.PaymentDeadline < now)
                .OrderBy(o => o.PaymentDeadline).Select(o => o.Id).Take(100).ToListAsync(ct);
            delivered = await db.Orders.AsNoTracking()
                .Where(o => o.Status == OrderStatuses.Delivered && o.AutoConfirmAt < now)
                .OrderBy(o => o.AutoConfirmAt).Select(o => o.Id).Take(100).ToListAsync(ct);
            var staleBefore = now.AddDays(-_staleDays);
            stale = await db.Orders.AsNoTracking()
                .Where(o => o.Status == OrderStatuses.Funded && o.FundedAt < staleBefore)
                .OrderBy(o => o.FundedAt).Select(o => o.Id).Take(100).ToListAsync(ct);
        }

        foreach (var id in unpaid) await ProcessAsync(id, (o, s) => s.SystemCancelAsync(o, "payment_timeout", ct), ct);
        foreach (var id in delivered) await ProcessAsync(id, (o, s) => s.AutoCompleteAsync(o, ct), ct);
        foreach (var id in stale) await ProcessAsync(id, (o, s) => s.SystemCancelAsync(o, "traveler_inactive", ct), ct);

        if (unpaid.Count + delivered.Count + stale.Count > 0)
            logger.LogInformation("Order timers: {Unpaid} expired, {Delivered} auto-confirmed, {Stale} refunded as inactive",
                unpaid.Count, delivered.Count, stale.Count);
    }

    private async Task ProcessAsync(Guid id, Func<Domain.Order, OrderService, Task> action, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OrdersDb>();
            var service = scope.ServiceProvider.GetRequiredService<OrderService>();
            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
            if (order is null) return;
            await action(order, service);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { /* another replica or a user action got there first */ }
        catch (ShipForMe.BuildingBlocks.Common.AppException) { /* state moved on meanwhile */ }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Timer action failed for order {OrderId}", id);
        }
    }
}
