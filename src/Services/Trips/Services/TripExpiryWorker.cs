using Microsoft.EntityFrameworkCore;
using ShipForMe.Trips.Data;

namespace ShipForMe.Trips.Services;

/// <summary>Closes trips whose departure time has passed so they disappear from search and stop accepting offers.</summary>
public sealed class TripExpiryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<TripExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExpireBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Trip expiry run failed");
            }
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
    }

    private async Task ExpireBatchAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TripsDb>();
        var trips = scope.ServiceProvider.GetRequiredService<TripService>();
        var now = clock.GetUtcNow();

        var due = await db.Trips
            .Where(t => (t.Status == "Active" || t.Status == "Full") && t.DepartureAt < now)
            .OrderBy(t => t.DepartureAt).Take(200).ToListAsync(ct);
        if (due.Count == 0) return;

        foreach (var trip in due)
        {
            trip.Expire();
            await trips.PublishChangeAsync(trip, ct);
        }

        try
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Expired {Count} trips", due.Count);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogDebug("Another replica expired some trips concurrently; will re-check next run");
        }
    }
}
