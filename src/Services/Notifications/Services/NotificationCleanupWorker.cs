using Microsoft.EntityFrameworkCore;
using ShipForMe.Notifications.Data;

namespace ShipForMe.Notifications.Services;

/// <summary>Keeps the table small: read notifications older than 90 days and stale device tokens are deleted daily.</summary>
public sealed class NotificationCleanupWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NotificationCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDb>();
                var now = clock.GetUtcNow();
                var read = await db.Notifications.Where(n => n.ReadAt != null && n.CreatedAt < now.AddDays(-90)).ExecuteDeleteAsync(stoppingToken);
                var old = await db.Notifications.Where(n => n.CreatedAt < now.AddDays(-365)).ExecuteDeleteAsync(stoppingToken);
                var devices = await db.Devices.Where(d => d.LastSeenAt < now.AddDays(-120)).ExecuteDeleteAsync(stoppingToken);
                if (read + old + devices > 0) logger.LogInformation("Cleanup removed {Read}+{Old} notifications and {Devices} devices", read, old, devices);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Notification cleanup failed"); }

            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }
}
