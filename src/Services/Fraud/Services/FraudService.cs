using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Contracts.Streams;
using ShipForMe.Contracts.Trust;
using ShipForMe.Fraud.Data;
using ShipForMe.Fraud.Domain;

namespace ShipForMe.Fraud.Services;

/// <summary>Consumes the fraud signal stream.</summary>
public sealed class FraudSignalHandler(FraudService fraud, RuleEngine engine, IRedisBlocklist blocklist) : IStreamHandler<FraudSignal>
{
    public async Task HandleAsync(FraudSignal signal, string key, CancellationToken ct)
    {
        var hits = await engine.EvaluateAsync(signal);

        if (await blocklist.IsBlockedAsync(signal.IpAddress, signal.DeviceId) && signal.UserId is not null)
            hits.Add(new RuleHit("blocklisted_origin", Severity.High, 40, "Activity from a blocked IP address or device"));

        if (hits.Count > 0) await fraud.ApplyAsync(signal, hits, ct);
    }
}

public sealed class FraudService(
    FraudDb db, IPublishEndpoint bus, IRiskScoreStore riskStore, IConnectionMultiplexer redis,
    IOptions<FraudOptions> options, TimeProvider clock, IAuditLog audit, ILogger<FraudService> logger)
{
    private readonly FraudOptions _o = options.Value;

    /// <summary>Records alerts for rule hits, updates the user's risk score and triggers the protective actions.</summary>
    public async Task ApplyAsync(FraudSignal signal, IReadOnlyList<RuleHit> hits, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        RiskProfile? profile = null;

        foreach (var hit in hits)
        {
            // The same rule on the same subject should not flood the queue: one alert per hour.
            var subject = signal.UserId?.ToString("N") ?? signal.IpAddress ?? "-";
            var fresh = await redis.GetDatabase().StringSetAsync($"fraud:alert:{hit.Rule}:{subject}", "1", TimeSpan.FromHours(1), When.NotExists);
            if (!fresh) continue;

            var alert = new FraudAlert
            {
                UserId = signal.UserId,
                OrderId = hit.OrderId,
                Rule = hit.Rule,
                Severity = hit.Severity,
                ScoreDelta = hit.ApplyToUser ? hit.ScoreDelta : 0,
                Details = hit.Details,
                IpAddress = signal.IpAddress
            };
            db.Alerts.Add(alert);

            if (signal.UserId is { } uid && hit.ApplyToUser)
            {
                profile ??= await db.Profiles.SingleOrDefaultAsync(p => p.UserId == uid, ct)
                            ?? db.Profiles.Add(new RiskProfile { UserId = uid }).Entity;
                profile.Score = Math.Min(100, profile.DecayedScore(now, _o.DecayPerDay) + hit.ScoreDelta);
                profile.LastIncidentAt = now;
                profile.UpdatedAt = now;
                profile.AlertCount++;
            }

            await bus.Publish(new FraudAlertRaised(alert.Id, alert.UserId, alert.OrderId, alert.Rule, alert.Severity.ToString(), profile?.Score ?? 0), ct);
            logger.LogWarning("Fraud rule {Rule} fired for user {User} (+{Delta}): {Details}", hit.Rule, signal.UserId, hit.ScoreDelta, hit.Details);

            if (hit.HoldOrder && hit.OrderId is { } order)
                await bus.Publish(new HoldOrderCommand(order, hit.Rule, "fraud"), ct);
        }

        if (profile is not null)
        {
            await riskStore.SetScoreAsync(profile.UserId, profile.Score, TimeSpan.FromDays(30));
            await ActOnScoreAsync(profile, ct);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ActOnScoreAsync(RiskProfile profile, CancellationToken ct)
    {
        var cache = redis.GetDatabase();

        if (profile.Score >= _o.StepUpScore &&
            await cache.StringSetAsync($"fraud:stepup:{profile.UserId:N}", "1", TimeSpan.FromDays(7), When.NotExists))
        {
            await bus.Publish(new RequireStepUpKycCommand(profile.UserId, "Unusual activity on your account"), ct);
        }

        if (profile.Score >= _o.ReviewScore &&
            await cache.StringSetAsync($"fraud:review:{profile.UserId:N}", "1", TimeSpan.FromDays(1), When.NotExists))
        {
            if (_o.AutoBlock)
            {
                await bus.Publish(new BlockUserCommand(profile.UserId, "Automated risk controls", "fraud"), ct);
            }
            else
            {
                db.Alerts.Add(new FraudAlert
                {
                    UserId = profile.UserId,
                    Rule = "manual_review_required",
                    Severity = Severity.Critical,
                    Details = $"Risk score reached {profile.Score}. Review the account and block it if appropriate."
                });
            }
        }
    }

    // ---------------------------------------------------------------- staff

    public async Task<PagedResult<AlertDto>> AlertsAsync(string? status, string? severity, Guid? userId, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Alerts.AsNoTracking().AsQueryable();
        if (Enum.TryParse<AlertStatus>(status, true, out var st)) query = query.Where(a => a.Status == st);
        if (Enum.TryParse<Severity>(severity, true, out var sv)) query = query.Where(a => a.Severity == sv);
        if (userId is { } u) query = query.Where(a => a.UserId == u);
        return await query.OrderByDescending(a => a.CreatedAt).ToPagedAsync(AlertDto.From, page, pageSize, ct);
    }

    public async Task<AlertDto> ReviewAsync(Guid alertId, Guid staffId, bool confirm, bool block, string? note, CancellationToken ct)
    {
        var alert = await db.Alerts.SingleOrDefaultAsync(a => a.Id == alertId, ct) ?? throw AppException.NotFound("Alert", alertId);
        var now = clock.GetUtcNow();
        alert.Review(confirm ? AlertStatus.Confirmed : AlertStatus.Dismissed, staffId, note, now);

        if (!confirm && alert.UserId is { } uid && alert.ScoreDelta > 0)
        {
            // A false positive hands the points back.
            var profile = await db.Profiles.SingleOrDefaultAsync(p => p.UserId == uid, ct);
            if (profile is not null)
            {
                profile.Score = Math.Max(0, profile.Score - alert.ScoreDelta);
                profile.UpdatedAt = now;
                await riskStore.SetScoreAsync(uid, profile.Score, TimeSpan.FromDays(30));
            }
        }

        if (confirm && block && alert.UserId is { } target)
            await bus.Publish(new BlockUserCommand(target, $"Fraud confirmed: {alert.Rule}", "fraud-review"), ct);

        audit.Record(confirm ? "fraud.alert_confirmed" : "fraud.alert_dismissed", "fraud_alert", alertId.ToString(), new { alert.Rule, block }, staffId);
        await db.SaveChangesAsync(ct);
        return AlertDto.From(alert);
    }

    public async Task<UserRiskDto> UserAsync(Guid userId, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId, ct);
        var alerts = await db.Alerts.AsNoTracking().Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).Take(50).ToListAsync(ct);
        var score = profile?.DecayedScore(clock.GetUtcNow(), _o.DecayPerDay) ?? 0;
        return new UserRiskDto(userId, score, profile?.AlertCount ?? 0, alerts.Select(AlertDto.From).ToList());
    }

    public async Task<FraudStatsDto> StatsAsync(CancellationToken ct)
    {
        var open = await db.Alerts.AsNoTracking().Where(a => a.Status == AlertStatus.Open)
            .GroupBy(a => a.Severity).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var since = clock.GetUtcNow().AddDays(-7);
        var week = await db.Alerts.CountAsync(a => a.CreatedAt > since, ct);
        var risky = await db.Profiles.CountAsync(p => p.Score >= _o.StepUpScore, ct);
        return new FraudStatsDto(open.ToDictionary(x => x.Key.ToString(), x => x.Count), week, risky);
    }

    // ---------------------------------------------------------------- block list

    public async Task<IReadOnlyList<BlockEntryDto>> BlockListAsync(CancellationToken ct) =>
        await db.BlockList.AsNoTracking().OrderByDescending(b => b.CreatedAt)
            .Select(b => new BlockEntryDto(b.Id, b.Kind, b.Value, b.Reason, b.ExpiresAt, b.CreatedAt)).Take(500).ToListAsync(ct);

    public async Task<BlockEntryDto> AddBlockAsync(Guid staffId, string kind, string value, string reason, DateTimeOffset? expiresAt, CancellationToken ct)
    {
        if (!BlockKinds.All.Contains(kind)) throw AppException.BadRequest("invalid_kind", "Kind must be 'ip' or 'device'.");
        value = value.Trim();
        if (await db.BlockList.AnyAsync(b => b.Kind == kind && b.Value == value, ct))
            throw AppException.Conflict("already_blocked", "This value is already on the block list.");

        var entry = new BlockListEntry { Kind = kind, Value = value, Reason = reason, ExpiresAt = expiresAt, CreatedBy = staffId };
        db.BlockList.Add(entry);
        TimeSpan? ttl = expiresAt is { } e ? e - clock.GetUtcNow() : null;
        if (ttl is { } t && t <= TimeSpan.Zero) throw AppException.BadRequest("invalid_expiry", "The expiry must be in the future.");
        if (ttl is { } lifetime) await redis.GetDatabase().StringSetAsync($"blocklist:{kind}:{value}", reason, lifetime);
        else await redis.GetDatabase().StringSetAsync($"blocklist:{kind}:{value}", reason);
        audit.Record("fraud.blocklist_added", "block_list", entry.Id.ToString(), new { kind, value }, staffId);
        await db.SaveChangesAsync(ct);
        return new BlockEntryDto(entry.Id, entry.Kind, entry.Value, entry.Reason, entry.ExpiresAt, entry.CreatedAt);
    }

    public async Task RemoveBlockAsync(Guid id, Guid staffId, CancellationToken ct)
    {
        var entry = await db.BlockList.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw AppException.NotFound("Block entry", id);
        db.BlockList.Remove(entry);
        await redis.GetDatabase().KeyDeleteAsync($"blocklist:{entry.Kind}:{entry.Value}");
        audit.Record("fraud.blocklist_removed", "block_list", id.ToString(), new { entry.Kind, entry.Value }, staffId);
        await db.SaveChangesAsync(ct);
    }
}

public interface IRedisBlocklist
{
    Task<bool> IsBlockedAsync(string? ip, string? deviceId);
}

public sealed class RedisBlocklist(IConnectionMultiplexer redis) : IRedisBlocklist
{
    public async Task<bool> IsBlockedAsync(string? ip, string? deviceId)
    {
        var db = redis.GetDatabase();
        if (!string.IsNullOrEmpty(ip) && await db.KeyExistsAsync($"blocklist:ip:{ip}")) return true;
        return !string.IsNullOrEmpty(deviceId) && await db.KeyExistsAsync($"blocklist:device:{deviceId}");
    }
}

public record AlertDto(Guid Id, Guid? UserId, Guid? OrderId, string Rule, string Severity, int ScoreDelta, string Details, string? IpAddress,
    string Status, Guid? ReviewedBy, DateTimeOffset? ReviewedAt, string? ReviewNote, DateTimeOffset CreatedAt)
{
    public static AlertDto From(FraudAlert a) => new(a.Id, a.UserId, a.OrderId, a.Rule, a.Severity.ToString(), a.ScoreDelta, a.Details, a.IpAddress,
        a.Status.ToString(), a.ReviewedBy, a.ReviewedAt, a.ReviewNote, a.CreatedAt);
}

public record UserRiskDto(Guid UserId, int Score, int AlertCount, IReadOnlyList<AlertDto> Alerts);
public record FraudStatsDto(IReadOnlyDictionary<string, int> OpenBySeverity, int AlertsLast7Days, int RiskyUsers);
public record BlockEntryDto(Guid Id, string Kind, string Value, string Reason, DateTimeOffset? ExpiresAt, DateTimeOffset CreatedAt);
