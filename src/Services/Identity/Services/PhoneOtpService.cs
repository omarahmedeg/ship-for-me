using System.Security.Cryptography;
using System.Text;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Redis;
using StackExchange.Redis;

namespace ShipForMe.Identity.Services;

/// <summary>
/// One-time codes for phone verification. Codes live only in Redis (hashed, 5 minute TTL), sends are throttled,
/// and verification attempts are capped so a code cannot be brute-forced. Security-critical: fails closed.
/// </summary>
public sealed class PhoneOtpService(IConnectionMultiplexer redis, IRateLimiter limiter)
{
    private static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(5);
    private const int MaxAttempts = 5;

    public async Task<string> IssueAsync(Guid userId, string phone)
    {
        var send = await limiter.TryAcquireAsync($"otp:send:{userId}", 3, TimeSpan.FromHours(1));
        if (!send.Allowed)
            throw AppException.TooManyRequests("Too many verification codes requested. Try again later.");

        var code = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
        var db = redis.GetDatabase();
        await db.StringSetAsync(CodeKey(userId), Digest(userId, phone, code), CodeTtl);
        await db.KeyDeleteAsync(AttemptsKey(userId));
        return code;
    }

    public async Task VerifyAsync(Guid userId, string phone, string code)
    {
        var db = redis.GetDatabase();
        var attempts = await db.StringIncrementAsync(AttemptsKey(userId));
        if (attempts == 1) await db.KeyExpireAsync(AttemptsKey(userId), CodeTtl);
        if (attempts > MaxAttempts)
            throw AppException.TooManyRequests("Too many incorrect attempts. Request a new code.");

        var stored = await db.StringGetAsync(CodeKey(userId));
        if (!stored.HasValue || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(stored.ToString()), Encoding.UTF8.GetBytes(Digest(userId, phone, code))))
            throw AppException.BadRequest("invalid_code", "The verification code is incorrect or has expired.");

        await db.KeyDeleteAsync([CodeKey(userId), AttemptsKey(userId)]);
    }

    private static string CodeKey(Guid userId) => $"otp:phone:{userId}";
    private static string AttemptsKey(Guid userId) => $"otp:phone:attempts:{userId}";

    private static string Digest(Guid userId, string phone, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}|{phone}|{code}")));
}
