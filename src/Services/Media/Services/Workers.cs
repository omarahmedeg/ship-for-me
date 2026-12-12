using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Trust;
using ShipForMe.Media.Data;
using ShipForMe.Media.Domain;

namespace ShipForMe.Media.Services;

/// <summary>
/// Verifies every upload before anyone else can read it: the real content must match the declared type
/// (magic bytes) and pass the antivirus scan. The result is announced with a FileScanned event.
/// </summary>
public sealed class FileScanWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<FileScanWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                await RecoverStuckAsync(stoppingToken);
                worked = await ScanBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "File scan run failed"); }

            if (!worked) await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task RecoverStuckAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDb>();
        var cutoff = clock.GetUtcNow().AddMinutes(-5);
        await db.Files.Where(f => f.State == StoredFileState.Scanning && f.UpdatedAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.State, StoredFileState.Uploaded).SetProperty(f => f.UpdatedAt, clock.GetUtcNow()), ct);
    }

    private async Task<bool> ScanBatchAsync(CancellationToken ct)
    {
        List<Guid> ids;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDb>();
            ids = await db.Files.AsNoTracking().Where(f => f.State == StoredFileState.Uploaded)
                .OrderBy(f => f.UpdatedAt).Select(f => f.Id).Take(20).ToListAsync(ct);
        }

        foreach (var id in ids) await ScanOneAsync(id, ct);
        return ids.Count > 0;
    }

    private async Task ScanOneAsync(Guid id, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDb>();
        var storage = scope.ServiceProvider.GetRequiredService<IObjectStorage>();
        var scanner = scope.ServiceProvider.GetRequiredService<IMalwareScanner>();
        var bus = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();

        // Claim the file; another replica that loses the race simply skips it.
        var claimed = await db.Files.Where(f => f.Id == id && f.State == StoredFileState.Uploaded)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.State, StoredFileState.Scanning).SetProperty(f => f.UpdatedAt, clock.GetUtcNow()), ct);
        if (claimed == 0) return;

        var file = await db.Files.SingleAsync(f => f.Id == id, ct);
        try
        {
            var head = new byte[16];
            int headRead;
            await using (var peek = await storage.OpenReadAsync(file.Key, ct))
                headRead = await peek.ReadAtLeastAsync(head, 16, throwOnEndOfStream: false, ct);

            if (!UploadRules.SignatureMatches(file.ContentType, head.AsSpan(0, headRead)))
            {
                await Finish(StoredFileState.Rejected, "content_mismatch", deleteObject: true);
                return;
            }

            await using var stream = await storage.OpenReadAsync(file.Key, ct);
            var result = await scanner.ScanAsync(stream, ct);
            if (result.Clean)
            {
                await Finish(StoredFileState.Clean, null, deleteObject: false);
            }
            else
            {
                audit.Record("file.infected", "file", id.ToString(), new { result.Signature, file.OwnerId });
                await Finish(StoredFileState.Infected, result.Signature, deleteObject: true);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Scanning file {FileId} failed; it will be retried", id);
            file.State = StoredFileState.Uploaded;
            file.Touched();
            await db.SaveChangesAsync(CancellationToken.None);
        }

        async Task Finish(StoredFileState state, string? reason, bool deleteObject)
        {
            if (deleteObject) await storage.DeleteAsync(file.Key, ct);
            file.State = state;
            file.RejectReason = reason is null ? null : reason.Length > 200 ? reason[..200] : reason;
            file.ScannedAt = clock.GetUtcNow();
            file.Touched();
            await bus.Publish(new FileScanned(file.Id, file.OwnerId, file.Purpose, file.PublicStatus), ct);
            await db.SaveChangesAsync(ct);
        }
    }
}

/// <summary>Removes abandoned upload slots and tombstones.</summary>
public sealed class FileCleanupWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<FileCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MediaDb>();
                var storage = scope.ServiceProvider.GetRequiredService<IObjectStorage>();
                var now = clock.GetUtcNow();

                var abandoned = await db.Files.Where(f => f.State == StoredFileState.Created && f.CreatedAt < now.AddHours(-24)).Take(200).ToListAsync(stoppingToken);
                foreach (var f in abandoned)
                {
                    try { await storage.DeleteAsync(f.Key, stoppingToken); } catch (Exception ex) { logger.LogWarning(ex, "Could not remove {Key}", f.Key); }
                    db.Files.Remove(f);
                }
                await db.SaveChangesAsync(stoppingToken);

                await db.Files.Where(f => f.State == StoredFileState.Deleted && f.UpdatedAt < now.AddDays(-30)).ExecuteDeleteAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "File cleanup failed"); }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }
}
