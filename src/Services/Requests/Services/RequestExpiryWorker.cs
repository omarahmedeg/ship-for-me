using Microsoft.EntityFrameworkCore;
using ShipForMe.Requests.Data;

namespace ShipForMe.Requests.Services;

/// <summary>Expires open requests past their needed-by date, or untouched for 60 days.</summary>
public sealed class RequestExpiryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RequestExpiryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan MaxOpenAge = TimeSpan.FromDays(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<RequestsDb>();
                var requests = scope.ServiceProvider.GetRequiredService<RequestService>();
                var now = clock.GetUtcNow();
                var cutoff = now - MaxOpenAge;

                var due = await db.Requests
                    .Where(r => r.Status == "Open" && ((r.NeededBy != null && r.NeededBy < now) || r.CreatedAt < cutoff))
                    .Take(200).ToListAsync(stoppingToken);

                foreach (var r in due)
                {
                    r.Expire();
                    await requests.PublishChangeAsync(r, stoppingToken);
                }
                if (due.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("Expired {Count} requests", due.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (DbUpdateConcurrencyException) { /* another replica got there first */ }
            catch (Exception ex) { logger.LogError(ex, "Request expiry run failed"); }

            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }
}
