using System.Text.Json;
using Confluent.Kafka;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.Contracts.Streams;

namespace ShipForMe.BuildingBlocks.Messaging;

public sealed class KafkaOptions
{
    public const string Section = "Kafka";

    public bool Enabled { get; set; }
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string SecurityProtocol { get; set; } = "Plaintext";
    public string? SaslMechanism { get; set; }
    public string? SaslUsername { get; set; }
    public string? SaslPassword { get; set; }
    public bool AutoCreateTopics { get; set; } = true;
    public int MaxHandlerRetries { get; set; } = 3;

    internal void Apply(ClientConfig config)
    {
        config.BootstrapServers = BootstrapServers;
        config.SecurityProtocol = Enum.Parse<SecurityProtocol>(SecurityProtocol, ignoreCase: true);
        if (!string.IsNullOrEmpty(SaslMechanism)) config.SaslMechanism = Enum.Parse<SaslMechanism>(SaslMechanism, ignoreCase: true);
        if (!string.IsNullOrEmpty(SaslUsername)) config.SaslUsername = SaslUsername;
        if (!string.IsNullOrEmpty(SaslPassword)) config.SaslPassword = SaslPassword;
    }
}

public interface IEventStreamProducer
{
    Task ProduceAsync(string topic, string key, string json, CancellationToken ct = default);
}

public sealed class NullEventStreamProducer(ILogger<NullEventStreamProducer> logger) : IEventStreamProducer
{
    public Task ProduceAsync(string topic, string key, string json, CancellationToken ct = default)
    {
        logger.LogTrace("Kafka disabled; dropping event for {Topic}", topic);
        return Task.CompletedTask;
    }
}

public sealed class KafkaEventStreamProducer : IEventStreamProducer, IDisposable
{
    private readonly IProducer<string, string> _producer;

    public KafkaEventStreamProducer(IOptions<KafkaOptions> options, ServiceInfo service, ILogger<KafkaEventStreamProducer> logger)
    {
        var config = new ProducerConfig
        {
            ClientId = service.Name,
            Acks = Acks.All,
            EnableIdempotence = true,
            CompressionType = CompressionType.Lz4,
            LingerMs = 5,
            MessageTimeoutMs = 30_000
        };
        options.Value.Apply(config);

        _producer = new ProducerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka producer error: {Reason}", e.Reason))
            .Build();
    }

    public async Task ProduceAsync(string topic, string key, string json, CancellationToken ct = default) =>
        await _producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = json }, ct);

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}

public static class KafkaExtensions
{
    public static WebApplicationBuilder AddKafkaProducer(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Services.Configure<KafkaOptions>(builder.Configuration.GetSection(KafkaOptions.Section));
        var options = builder.Configuration.GetSection(KafkaOptions.Section).Get<KafkaOptions>() ?? new KafkaOptions();

        if (options.Enabled)
        {
            builder.Services.AddSingleton<IEventStreamProducer, KafkaEventStreamProducer>();
            builder.Services.AddHealthChecks().AddCheck("kafka", new KafkaHealthCheck(options), tags: ["kafka"]);
        }
        else
        {
            builder.Services.AddSingleton<IEventStreamProducer, NullEventStreamProducer>();
        }
        return builder;
    }

    /// <summary>Registers a Kafka consumer-group worker that dispatches each record to <typeparamref name="THandler"/>.</summary>
    public static WebApplicationBuilder AddStreamConsumer<TMessage, THandler>(
        this WebApplicationBuilder builder, string topic, string groupId)
        where THandler : class, IStreamHandler<TMessage>
    {
        builder.Services.AddScoped<THandler>();
        builder.Services.AddHostedService(sp => new KafkaStreamConsumer<TMessage, THandler>(
            topic, groupId,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IOptions<KafkaOptions>>(),
            sp.GetRequiredService<IEventStreamProducer>(),
            sp.GetRequiredService<ILogger<KafkaStreamConsumer<TMessage, THandler>>>()));
        return builder;
    }
}

public interface IStreamHandler<in TMessage>
{
    /// <summary>Handle one record. Must be idempotent: Kafka delivers at-least-once.</summary>
    Task HandleAsync(TMessage message, string key, CancellationToken ct);
}

/// <summary>
/// Consumer-group worker. Offsets are committed only after the handler succeeds; a record that keeps failing is
/// parked on <c>{topic}.dlt</c> so one poison message cannot block the partition.
/// </summary>
public sealed class KafkaStreamConsumer<TMessage, THandler>(
    string topic, string groupId, IServiceScopeFactory scopes, IOptions<KafkaOptions> options,
    IEventStreamProducer deadLetters, ILogger<KafkaStreamConsumer<TMessage, THandler>> logger)
    : BackgroundService where THandler : class, IStreamHandler<TMessage>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Kafka disabled; consumer for {Topic} not started", topic);
            return Task.CompletedTask;
        }
        return Task.Run(() => RunAsync(stoppingToken), stoppingToken);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var config = new ConsumerConfig
        {
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            EnablePartitionEof = false,
            AllowAutoCreateTopics = options.Value.AutoCreateTopics,
            PartitionAssignmentStrategy = PartitionAssignmentStrategy.CooperativeSticky
        };
        options.Value.Apply(config);

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka consumer error on {Topic}: {Reason}", topic, e.Reason))
            .Build();
        consumer.Subscribe(topic);
        logger.LogInformation("Consuming {Topic} as group {Group}", topic, groupId);

        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? record = null;
            try
            {
                record = consumer.Consume(TimeSpan.FromSeconds(1));
                if (record is null) continue;

                await HandleWithRetryAsync(record, ct);
                consumer.Commit(record);
            }
            catch (OperationCanceledException) { break; }
            catch (ConsumeException ex)
            {
                logger.LogWarning(ex, "Consume failed on {Topic}", topic);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected consumer failure on {Topic}", topic);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }

        consumer.Close();
    }

    private async Task HandleWithRetryAsync(ConsumeResult<string, string> record, CancellationToken ct)
    {
        TMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<TMessage>(record.Message.Value, Json);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Undeserializable record at {Offset} on {Topic}; parking", record.TopicPartitionOffset, topic);
            await deadLetters.ProduceAsync(Topics.DeadLetter(topic), record.Message.Key, record.Message.Value, ct);
            return;
        }
        if (message is null) return;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<THandler>().HandleAsync(message, record.Message.Key, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (attempt >= options.Value.MaxHandlerRetries)
                {
                    logger.LogError(ex, "Handler failed {Attempts} times for {Offset} on {Topic}; parking on DLT",
                        attempt, record.TopicPartitionOffset, topic);
                    await deadLetters.ProduceAsync(Topics.DeadLetter(topic), record.Message.Key, record.Message.Value, ct);
                    return;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(250 * Math.Pow(2, attempt)), ct);
            }
        }
    }
}

internal sealed class KafkaHealthCheck(KafkaOptions options) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var config = new AdminClientConfig();
            options.Apply(config);
            using var admin = new AdminClientBuilder(config).Build();
            var meta = admin.GetMetadata(TimeSpan.FromSeconds(3));
            return Task.FromResult(meta.Brokers.Count > 0
                ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy()
                : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("No Kafka brokers available"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("Kafka unreachable", ex));
        }
    }
}
