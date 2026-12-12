using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using ShipForMe.AdminBff.Data;
using ShipForMe.AdminBff.Domain;
using ShipForMe.BuildingBlocks.Common;

namespace ShipForMe.AdminBff.Services;

public record AuditDto(Guid Id, string Service, Guid? ActorId, string? ActorRole, string Action, string EntityType, string EntityId, JsonNode? Data, DateTimeOffset At);
public record MetricPoint(DateOnly Day, long Count, decimal Amount);
public record DashboardDto(
    IReadOnlyDictionary<string, long> Today, IReadOnlyDictionary<string, long> Last7Days, IReadOnlyDictionary<string, long> Last30Days,
    IReadOnlyDictionary<string, decimal> GmvLast30Days, IReadOnlyDictionary<string, decimal> RevenueLast30Days);
public record FlagDto(string Key, string? Description, bool Enabled, int RolloutPercent, DateTimeOffset UpdatedAt);
public record UpsertFlagRequest(string? Description, bool Enabled, int RolloutPercent);
public record QueueDto(string Name, string Source, long Messages);
public record ServiceHealthDto(string Service, string Status, int? LatencyMs, string? Error);

public sealed class AuditQueries(AdminDb db)
{
    public async Task<PagedResult<AuditDto>> SearchAsync(
        Guid? actorId, string? action, string? entityType, string? entityId, DateTimeOffset? from, DateTimeOffset? to,
        int? page, int? pageSize, CancellationToken ct)
    {
        var q = db.Audit.AsNoTracking().AsQueryable();
        if (actorId is { } a) q = q.Where(x => x.ActorId == a);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(x => x.Action.StartsWith(action));
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(x => x.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(x => x.EntityId == entityId);
        if (from is { } f) q = q.Where(x => x.At >= f);
        if (to is { } t) q = q.Where(x => x.At <= t);

        return await q.OrderByDescending(x => x.At).ToPagedAsync(x => new AuditDto(
            x.Id, x.Service, x.ActorId, x.ActorRole, x.Action, x.EntityType, x.EntityId,
            string.IsNullOrEmpty(x.DataJson) ? null : JsonNode.Parse(x.DataJson), x.At), page, pageSize, ct);
    }
}

public sealed class DashboardQueries(AdminDb db, TimeProvider clock)
{
    private static readonly string[] Gmv = ["order.created"];

    public async Task<DashboardDto> GetAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var from30 = today.AddDays(-29);
        var rows = await db.Metrics.AsNoTracking().Where(m => m.Day >= from30).ToListAsync(ct);

        Dictionary<string, long> Sum(DateOnly from) =>
            rows.Where(r => r.Day >= from).GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Sum(r => r.Count));

        var gmv = rows.Where(r => Gmv.Contains(r.Name) && r.Currency != "").GroupBy(r => r.Currency).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
        var revenue = rows.Where(r => r.Name == "payment.released" && r.Currency != "").GroupBy(r => r.Currency).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
        return new DashboardDto(Sum(today), Sum(today.AddDays(-6)), Sum(from30), gmv, revenue);
    }

    public async Task<IReadOnlyDictionary<string, List<MetricPoint>>> SeriesAsync(string[] names, int days, CancellationToken ct)
    {
        days = Math.Clamp(days, 1, 180);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var from = today.AddDays(-(days - 1));
        var rows = await db.Metrics.AsNoTracking().Where(m => names.Contains(m.Name) && m.Day >= from).ToListAsync(ct);

        return names.Distinct().ToDictionary(n => n, n =>
            Enumerable.Range(0, days).Select(i => from.AddDays(i)).Select(d =>
            {
                var day = rows.Where(r => r.Name == n && r.Day == d).ToList();
                return new MetricPoint(d, day.Sum(r => r.Count), day.Sum(r => r.Amount));
            }).ToList());
    }
}

/// <summary>Runtime switches for the web app and the services. Evaluated per user so a rollout is stable.</summary>
public sealed class FeatureFlagService(AdminDb db, HybridCache cache)
{
    private const string Tag = "flags";

    public static readonly (string Key, string Description, bool Enabled)[] Defaults =
    [
        ("registrations", "Allow new accounts to sign up", true),
        ("chat", "Enable in-app chat", true),
        ("payouts", "Allow traveler payout requests", true),
        ("new-orders", "Allow new orders to be created", true),
        ("maintenance", "Show the maintenance banner and block writes in the web app", false)
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        foreach (var (key, description, enabled) in Defaults)
        {
            if (await db.Flags.AnyAsync(f => f.Key == key, ct)) continue;
            db.Flags.Add(new FeatureFlag { Key = key, Description = description, Enabled = enabled });
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<FlagDto>> AllAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync("flags:all", async c => await db.Flags.AsNoTracking().OrderBy(f => f.Key)
                .Select(f => new FlagDto(f.Key, f.Description, f.Enabled, f.RolloutPercent, f.UpdatedAt)).ToListAsync(c),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(30), LocalCacheExpiration = TimeSpan.FromSeconds(15) }, [Tag], ct);

    /// <summary>The flags as seen by one user. Anonymous callers only get flags that are fully rolled out.</summary>
    public async Task<Dictionary<string, bool>> EvaluateAsync(string? subject, CancellationToken ct)
    {
        var flags = await AllAsync(ct);
        return flags.ToDictionary(f => f.Key, f => IsOn(f, subject));
    }

    public static bool IsOn(FlagDto flag, string? subject)
    {
        if (!flag.Enabled) return false;
        if (flag.RolloutPercent >= 100) return true;
        if (flag.RolloutPercent <= 0 || string.IsNullOrEmpty(subject)) return false;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{flag.Key}:{subject}"));
        return BitConverter.ToUInt32(hash, 0) % 100 < flag.RolloutPercent;
    }

    public async Task<FlagDto> UpsertAsync(string key, UpsertFlagRequest req, Guid adminId, CancellationToken ct)
    {
        var flag = await db.Flags.SingleOrDefaultAsync(f => f.Key == key, ct);
        if (flag is null) { flag = new FeatureFlag { Key = key }; db.Flags.Add(flag); }
        flag.Description = req.Description ?? flag.Description;
        flag.Enabled = req.Enabled;
        flag.RolloutPercent = Math.Clamp(req.RolloutPercent, 0, 100);
        flag.UpdatedAt = DateTimeOffset.UtcNow;
        flag.UpdatedBy = adminId;
        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(Tag, ct);
        return new FlagDto(flag.Key, flag.Description, flag.Enabled, flag.RolloutPercent, flag.UpdatedAt);
    }
}

public class RabbitManagementOptions
{
    public string Url { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string VirtualHost { get; set; } = "/";
}

/// <summary>
/// Operator tooling for messages that exhausted their retries (MassTransit parks them on "*_error" queues).
/// Only those queues can be touched, so this endpoint cannot be used to tamper with live traffic.
/// </summary>
public sealed class DeadLetterService(HttpClient http, IOptions<RabbitManagementOptions> options, ILogger<DeadLetterService> logger)
{
    private RabbitManagementOptions O => options.Value;
    private string Vhost => Uri.EscapeDataString(O.VirtualHost);

    private static bool IsDeadLetter(string name) => name.EndsWith("_error", StringComparison.Ordinal) || name.EndsWith("_skipped", StringComparison.Ordinal);

    public async Task<IReadOnlyList<QueueDto>> ListAsync(CancellationToken ct)
    {
        EnsureConfigured();
        var queues = await http.GetFromJsonAsync<JsonArray>($"/api/queues/{Vhost}?columns=name,messages", ct) ?? [];
        return queues
            .Select(q => new QueueDto(q!["name"]!.GetValue<string>(), "rabbitmq", q["messages"]?.GetValue<long>() ?? 0))
            .Where(q => IsDeadLetter(q.Name) && q.Messages > 0)
            .OrderByDescending(q => q.Messages).ToList();
    }

    public async Task<JsonArray> PeekAsync(string queue, int count, CancellationToken ct)
    {
        EnsureConfigured();
        RequireDeadLetter(queue);
        var response = await http.PostAsJsonAsync($"/api/queues/{Vhost}/{Uri.EscapeDataString(queue)}/get",
            new { count = Math.Clamp(count, 1, 20), ackmode = "reject_requeue_true", encoding = "auto", truncate = 20000 }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonArray>(ct) ?? [];
    }

    /// <summary>Moves messages from the error queue back to the queue they failed on, so consumers retry them.</summary>
    public async Task<int> RequeueAsync(string queue, int count, CancellationToken ct)
    {
        EnsureConfigured();
        RequireDeadLetter(queue);
        var target = queue[..queue.LastIndexOf('_')];

        var response = await http.PostAsJsonAsync($"/api/queues/{Vhost}/{Uri.EscapeDataString(queue)}/get",
            new { count = Math.Clamp(count, 1, 100), ackmode = "ack_requeue_false", encoding = "auto", truncate = 1_000_000 }, ct);
        response.EnsureSuccessStatusCode();
        var messages = await response.Content.ReadFromJsonAsync<JsonArray>(ct) ?? [];

        var moved = 0;
        foreach (var message in messages)
        {
            var properties = message!["properties"]?.DeepClone() as JsonObject ?? new JsonObject();
            if (properties["headers"] is JsonObject headers)
                foreach (var key in headers.Select(h => h.Key).Where(k => k.StartsWith("MT-Fault-", StringComparison.OrdinalIgnoreCase) || k.StartsWith("MT-Reason", StringComparison.OrdinalIgnoreCase)).ToList())
                    headers.Remove(key);

            var publish = await http.PostAsJsonAsync($"/api/exchanges/{Vhost}/amq.default/publish", new
            {
                properties,
                routing_key = target,
                payload = message["payload"]!.GetValue<string>(),
                payload_encoding = message["payload_encoding"]?.GetValue<string>() ?? "string"
            }, ct);
            publish.EnsureSuccessStatusCode();
            moved++;
        }
        logger.LogWarning("Requeued {Count} messages from {Queue} to {Target}", moved, queue, target);
        return moved;
    }

    public async Task PurgeAsync(string queue, CancellationToken ct)
    {
        EnsureConfigured();
        RequireDeadLetter(queue);
        var response = await http.DeleteAsync($"/api/queues/{Vhost}/{Uri.EscapeDataString(queue)}/contents", ct);
        response.EnsureSuccessStatusCode();
        logger.LogWarning("Purged dead-letter queue {Queue}", queue);
    }

    private static void RequireDeadLetter(string queue)
    {
        if (!IsDeadLetter(queue)) throw AppException.BadRequest("not_dead_letter", "Only error queues can be managed here.");
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(O.Url)) throw AppException.Unavailable("The message broker management API is not configured.");
    }
}

public class HealthOptions
{
    /// <summary>Service name to base URL, e.g. identity: http://identity:8080</summary>
    public Dictionary<string, string> Targets { get; set; } = [];
}

public sealed class SystemHealthService(IHttpClientFactory factory, IOptions<HealthOptions> options)
{
    public async Task<IReadOnlyList<ServiceHealthDto>> CheckAsync(CancellationToken ct)
    {
        var tasks = options.Value.Targets.Select(async t =>
        {
            var client = factory.CreateClient("health");
            var started = DateTime.UtcNow;
            try
            {
                using var response = await client.GetAsync($"{t.Value.TrimEnd('/')}/health/ready", ct);
                var ms = (int)(DateTime.UtcNow - started).TotalMilliseconds;
                return new ServiceHealthDto(t.Key, response.IsSuccessStatusCode ? "Healthy" : "Unhealthy", ms, response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                return new ServiceHealthDto(t.Key, "Down", null, ex.GetType().Name);
            }
        });
        return (await Task.WhenAll(tasks)).OrderBy(s => s.Service).ToList();
    }
}
