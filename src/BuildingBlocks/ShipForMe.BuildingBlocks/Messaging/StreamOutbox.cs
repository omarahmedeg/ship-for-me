using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.Contracts.Streams;

namespace ShipForMe.BuildingBlocks.Messaging;

/// <summary>
/// Outbox for the Kafka event streams. Rows are written in the same transaction as the business change,
/// then relayed to Kafka by <see cref="StreamOutboxDispatcher{TDb}"/>, so the database and the stream can never diverge.
/// </summary>
public class StreamOutboxMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Topic { get; set; } = default!;
    public string Key { get; set; } = default!;
    public string Payload { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public interface IHasStreamOutbox
{
    DbSet<StreamOutboxMessage> StreamOutbox { get; }
}

public static class StreamOutboxModel
{
    public static ModelBuilder AddStreamOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StreamOutboxMessage>(e =>
        {
            e.ToTable("stream_outbox");
            e.HasKey(x => x.Id);
            e.Property(x => x.Topic).HasMaxLength(200);
            e.Property(x => x.Key).HasMaxLength(200);
            e.HasIndex(x => x.CreatedAt).HasFilter("\"ProcessedAt\" IS NULL").HasDatabaseName("ix_stream_outbox_pending");
        });
        return modelBuilder;
    }
}

public static class StreamJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

public interface IStreamOutbox
{
    /// <summary>Queues an event for the Kafka topic. Persisted when the caller's SaveChanges commits.</summary>
    void Enqueue<T>(string topic, string key, T payload);
}

public sealed class StreamOutbox<TDb>(TDb db) : IStreamOutbox where TDb : DbContext, IHasStreamOutbox
{
    public void Enqueue<T>(string topic, string key, T payload) =>
        db.StreamOutbox.Add(new StreamOutboxMessage
        {
            Topic = topic,
            Key = key,
            Payload = JsonSerializer.Serialize(payload, StreamJson.Options)
        });
}

/// <summary>Relays pending outbox rows to Kafka in order, using row locks so multiple replicas never double-send.</summary>
public sealed class StreamOutboxDispatcher<TDb>(
    IServiceScopeFactory scopes, IEventStreamProducer producer, ILogger<StreamOutboxDispatcher<TDb>> logger)
    : BackgroundService where TDb : DbContext, IHasStreamOutbox
{
    private const int BatchSize = 100;
    private DateTimeOffset _lastCleanup = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromMilliseconds(500);
            try
            {
                var processed = await DispatchBatchAsync(stoppingToken);
                if (processed == BatchSize) delay = TimeSpan.Zero;
                await CleanupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Stream outbox dispatch failed; will retry");
                delay = TimeSpan.FromSeconds(5);
            }

            if (delay > TimeSpan.Zero) await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task<int> DispatchBatchAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDb>();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.StreamOutbox
            .FromSqlRaw("""SELECT * FROM stream_outbox WHERE "ProcessedAt" IS NULL ORDER BY "CreatedAt" LIMIT {0} FOR UPDATE SKIP LOCKED""", BatchSize)
            .ToListAsync(ct);

        foreach (var message in batch)
        {
            try
            {
                await producer.ProduceAsync(message.Topic, message.Key, message.Payload, ct);
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                logger.LogWarning(ex, "Failed to publish stream message {MessageId} to {Topic}", message.Id, message.Topic);
                break; // preserve ordering: stop at the first failure and retry on the next tick
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return batch.Count;
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow - _lastCleanup < TimeSpan.FromHours(1)) return;
        _lastCleanup = DateTimeOffset.UtcNow;

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDb>();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-7);
        var deleted = await db.StreamOutbox.Where(m => m.ProcessedAt != null && m.ProcessedAt < cutoff).ExecuteDeleteAsync(ct);
        if (deleted > 0) logger.LogInformation("Purged {Count} processed stream outbox rows", deleted);
    }
}

// ---------------------------------------------------------------------------------------------
// Typed helpers so services never touch topic names or serialisation directly.
// ---------------------------------------------------------------------------------------------
public interface IAuditLog
{
    void Record(string action, string entityType, string entityId, object? data = null, Guid? actorId = null);
}

public interface IFraudSignals
{
    void Emit(string type, Guid? userId, decimal? value = null, Dictionary<string, string>? data = null);
}

public interface IAnalytics
{
    void Track(string name, Guid? userId = null, Guid? orderId = null, decimal? amount = null, string? currency = null, Dictionary<string, string>? dimensions = null);
}

internal sealed class StreamHelpers(IStreamOutbox outbox, ICurrentUser user, ServiceInfo service, TimeProvider clock)
    : IAuditLog, IFraudSignals, IAnalytics
{
    public void Record(string action, string entityType, string entityId, object? data = null, Guid? actorId = null)
    {
        var evt = new AuditEvent(
            Guid.CreateVersion7(), service.Name, actorId ?? user.UserId, user.Role, action, entityType, entityId,
            data is null ? null : JsonSerializer.Serialize(data, StreamJson.Options), clock.GetUtcNow());
        outbox.Enqueue(Topics.Audit, $"{entityType}:{entityId}", evt);
    }

    public void Emit(string type, Guid? userId, decimal? value = null, Dictionary<string, string>? data = null)
    {
        var evt = new FraudSignal(userId ?? user.UserId, type, user.IpAddress, user.DeviceId, value, user.Country, data, clock.GetUtcNow());
        outbox.Enqueue(Topics.FraudSignals, (evt.UserId?.ToString()) ?? evt.IpAddress ?? "unknown", evt);
    }

    public void Track(string name, Guid? userId = null, Guid? orderId = null, decimal? amount = null, string? currency = null, Dictionary<string, string>? dimensions = null)
    {
        var evt = new AnalyticsEvent(name, userId, orderId, amount, currency, dimensions, clock.GetUtcNow());
        outbox.Enqueue(Topics.Analytics, (orderId ?? userId)?.ToString() ?? name, evt);
    }
}

public static class StreamExtensions
{
    /// <summary>
    /// Wires the Kafka producer, the stream outbox and its dispatcher for <typeparamref name="TDb"/>.
    /// With <c>Kafka:Enabled=false</c> events are drained to a no-op producer (RabbitMQ-only deployments).
    /// </summary>
    public static WebApplicationBuilder AddEventStream<TDb>(this WebApplicationBuilder builder, string serviceName)
        where TDb : DbContext, IHasStreamOutbox
    {
        builder.AddKafkaProducer(serviceName);

        builder.Services.AddScoped<IStreamOutbox, StreamOutbox<TDb>>();
        builder.Services.AddScoped<StreamHelpers>();
        builder.Services.AddScoped<IAuditLog>(sp => sp.GetRequiredService<StreamHelpers>());
        builder.Services.AddScoped<IFraudSignals>(sp => sp.GetRequiredService<StreamHelpers>());
        builder.Services.AddScoped<IAnalytics>(sp => sp.GetRequiredService<StreamHelpers>());
        builder.Services.AddHostedService<StreamOutboxDispatcher<TDb>>();
        return builder;
    }
}
