using ShipForMe.BuildingBlocks.Common;
using StackExchange.Redis;

namespace ShipForMe.BuildingBlocks.Redis;

// ---------------------------------------------------------------------------------------------
// Rate limiter (distributed sliding window). Used by the gateway, OTP throttles, handover-code lockout
// and as the hot-counter primitive for fraud velocity rules.
// ---------------------------------------------------------------------------------------------
public record RateLimitResult(bool Allowed, long Count, TimeSpan RetryAfter);

public interface IRateLimiter
{
    /// <summary>Records a hit if under the limit. Returns whether the hit was allowed.</summary>
    Task<RateLimitResult> TryAcquireAsync(string key, int limit, TimeSpan window);

    /// <summary>Counts hits in the window without recording a new one.</summary>
    Task<long> CountAsync(string key, TimeSpan window);

    /// <summary>Clears a counter (e.g. after a successful login).</summary>
    Task ResetAsync(string key);
}

public sealed class RedisRateLimiter(IConnectionMultiplexer redis) : IRateLimiter
{
    private const string Script = """
        local key = KEYS[1]
        local now = tonumber(ARGV[1])
        local window = tonumber(ARGV[2])
        local limit = tonumber(ARGV[3])
        local member = ARGV[4]
        redis.call('ZREMRANGEBYSCORE', key, 0, now - window)
        local count = redis.call('ZCARD', key)
        if count >= limit then
          local oldest = redis.call('ZRANGE', key, 0, 0, 'WITHSCORES')
          local retry = window
          if oldest[2] then retry = window - (now - tonumber(oldest[2])) end
          return {0, count, retry}
        end
        redis.call('ZADD', key, now, member)
        redis.call('PEXPIRE', key, window)
        return {1, count + 1, 0}
        """;

    public async Task<RateLimitResult> TryAcquireAsync(string key, int limit, TimeSpan window)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var result = (RedisResult[])(await redis.GetDatabase().ScriptEvaluateAsync(
            Script,
            [(RedisKey)$"rl:{key}"],
            [now, (long)window.TotalMilliseconds, limit, $"{now}:{Guid.NewGuid():N}"]))!;

        return new RateLimitResult((long)result[0] == 1, (long)result[1], TimeSpan.FromMilliseconds(Math.Max((long)result[2], 0)));
    }

    public async Task<long> CountAsync(string key, TimeSpan window)
    {
        var db = redis.GetDatabase();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return await db.SortedSetLengthAsync($"rl:{key}", now - (long)window.TotalMilliseconds, double.PositiveInfinity);
    }

    public Task ResetAsync(string key) => redis.GetDatabase().KeyDeleteAsync($"rl:{key}");
}

// ---------------------------------------------------------------------------------------------
// Distributed lock (single-instance Redis lock with owner token + compare-and-delete release).
// PostgreSQL constraints remain the final guard; locks prevent redundant parallel work.
// ---------------------------------------------------------------------------------------------
public interface IDistributedLock
{
    Task<IAsyncDisposable?> TryAcquireAsync(string resource, TimeSpan ttl);

    /// <summary>Waits up to <paramref name="wait"/> for the lock; throws 409 when it cannot be acquired.</summary>
    Task<IAsyncDisposable> AcquireAsync(string resource, TimeSpan ttl, TimeSpan? wait = null);
}

public sealed class RedisDistributedLock(IConnectionMultiplexer redis) : IDistributedLock
{
    private const string ReleaseScript =
        "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    public async Task<IAsyncDisposable?> TryAcquireAsync(string resource, TimeSpan ttl)
    {
        var db = redis.GetDatabase();
        var key = $"lock:{resource}";
        var token = Guid.NewGuid().ToString("N");
        var acquired = await db.StringSetAsync(key, token, ttl, When.NotExists);
        return acquired ? new Handle(db, key, token) : null;
    }

    public async Task<IAsyncDisposable> AcquireAsync(string resource, TimeSpan ttl, TimeSpan? wait = null)
    {
        var deadline = DateTime.UtcNow + (wait ?? TimeSpan.FromSeconds(5));
        while (true)
        {
            var handle = await TryAcquireAsync(resource, ttl);
            if (handle is not null) return handle;
            if (DateTime.UtcNow >= deadline)
                throw AppException.Conflict("resource_busy", "The resource is being modified by another request. Please retry.");
            await Task.Delay(Random.Shared.Next(25, 100));
        }
    }

    private sealed class Handle(IDatabase db, string key, string token) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() =>
            await db.ScriptEvaluateAsync(ReleaseScript, [(RedisKey)key], [(RedisValue)token]);
    }
}

// ---------------------------------------------------------------------------------------------
// Token denylist: lets "logout" and "block user" take effect before a JWT expires.
// ---------------------------------------------------------------------------------------------
public interface ITokenDenylist
{
    Task RevokeTokenAsync(string jti, TimeSpan ttl);
    Task RevokeUserAsync(Guid userId, TimeSpan ttl);
    Task RestoreUserAsync(Guid userId);
    Task<bool> IsRevokedAsync(Guid userId, string? jti);
}

public sealed class RedisTokenDenylist(IConnectionMultiplexer redis) : ITokenDenylist
{
    public Task RevokeTokenAsync(string jti, TimeSpan ttl) =>
        redis.GetDatabase().StringSetAsync($"deny:jti:{jti}", "1", ttl);

    public Task RevokeUserAsync(Guid userId, TimeSpan ttl) =>
        redis.GetDatabase().StringSetAsync($"deny:user:{userId}", "1", ttl);

    public Task RestoreUserAsync(Guid userId) =>
        redis.GetDatabase().KeyDeleteAsync($"deny:user:{userId}");

    public async Task<bool> IsRevokedAsync(Guid userId, string? jti)
    {
        var db = redis.GetDatabase();
        var keys = jti is null
            ? new RedisKey[] { $"deny:user:{userId}" }
            : [$"deny:user:{userId}", $"deny:jti:{jti}"];
        return await db.KeyExistsAsync(keys) > 0;
    }
}

// ---------------------------------------------------------------------------------------------
// Risk score store: the Fraud service writes, checkout paths read in milliseconds.
// ---------------------------------------------------------------------------------------------
public interface IRiskScoreStore
{
    Task<int> GetScoreAsync(Guid userId);
    Task SetScoreAsync(Guid userId, int score, TimeSpan ttl);
}

public sealed class RedisRiskScoreStore(IConnectionMultiplexer redis) : IRiskScoreStore
{
    public async Task<int> GetScoreAsync(Guid userId)
    {
        var value = await redis.GetDatabase().StringGetAsync($"risk:user:{userId}");
        return value.HasValue ? (int)value : 0;
    }

    public Task SetScoreAsync(Guid userId, int score, TimeSpan ttl) =>
        redis.GetDatabase().StringSetAsync($"risk:user:{userId}", score, ttl);
}
