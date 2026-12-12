using System.Globalization;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Redis;
using StackExchange.Redis;

namespace ShipForMe.Gateway.Middleware;

public class RateLimitRule
{
    /// <summary>Path prefix this rule applies to (relative to the host root). Longest match wins.</summary>
    public string Prefix { get; set; } = "/";
    public int Limit { get; set; }
    public int WindowSeconds { get; set; } = 60;

    /// <summary>When true the counter is keyed by caller IP even for signed-in users (credential endpoints).</summary>
    public bool ByIp { get; set; }

    /// <summary>Exempt paths, e.g. signed webhooks from the payment provider.</summary>
    public bool Exempt { get; set; }
}

public class GatewayOptions
{
    /// <summary>Anonymous callers, per IP.</summary>
    public int AnonymousPerMinute { get; set; } = 120;
    /// <summary>Signed-in callers, per user.</summary>
    public int UserPerMinute { get; set; } = 600;
    public bool FailOpenWhenRedisDown { get; set; } = true;
    public List<RateLimitRule> Rules { get; set; } =
    [
        new() { Prefix = "/api/v1/auth/", Limit = 30, ByIp = true },
        new() { Prefix = "/api/v1/account/phone/", Limit = 10, ByIp = true },
        new() { Prefix = "/api/v1/files/upload-url", Limit = 40 },
        new() { Prefix = "/api/v1/payments/", Limit = 120 },
        new() { Prefix = "/api/v1/webhooks/", Exempt = true },
        new() { Prefix = "/hubs/", Limit = 60, ByIp = true }
    ];
}

/// <summary>
/// First line of defence: rejects callers whose IP or device was put on the fraud block list. The Fraud service
/// mirrors its list into Redis; Redis being unreachable never takes the whole site down.
/// </summary>
public sealed class BlocklistMiddleware(RequestDelegate next, IConnectionMultiplexer redis, ILogger<BlocklistMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/health") || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        try
        {
            var db = redis.GetDatabase();
            var keys = new List<RedisKey>(2);

            if (context.Connection.RemoteIpAddress is { } ip)
                keys.Add($"blocklist:ip:{(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip)}");

            var device = context.Request.Headers["X-Device-Id"].ToString();
            if (device.Length is > 0 and <= 128)
                keys.Add($"blocklist:device:{device}");

            if (keys.Count > 0 && await db.KeyExistsAsync([.. keys]) > 0)
            {
                logger.LogWarning("Blocked request from {Ip} device {Device}", context.Connection.RemoteIpAddress, device);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "about:blank",
                    title = "Access denied",
                    status = 403,
                    code = "blocked",
                    detail = "This device or network has been blocked. Contact support if you think this is a mistake."
                });
                return;
            }
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogError(ex, "Block list lookup failed; allowing request");
        }

        await next(context);
    }
}

/// <summary>Distributed sliding-window limits shared by every gateway replica.</summary>
public sealed class RateLimitMiddleware(RequestDelegate next, IRateLimiter limiter, IOptions<GatewayOptions> options, ILogger<RateLimitMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";
        if (path.StartsWith("/health", StringComparison.Ordinal) || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        var o = options.Value;
        var rule = o.Rules
            .Where(r => path.StartsWith(r.Prefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Prefix.Length)
            .FirstOrDefault();

        if (rule is { Exempt: true })
        {
            await next(context);
            return;
        }

        var userId = context.User.FindFirst("sub")?.Value;
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var byIp = rule?.ByIp == true || userId is null;

        var limit = rule?.Limit > 0 ? rule.Limit : byIp ? o.AnonymousPerMinute : o.UserPerMinute;
        var window = TimeSpan.FromSeconds(rule?.WindowSeconds ?? 60);
        var key = $"gw:{rule?.Prefix ?? "default"}:{(byIp ? $"ip:{ip}" : $"u:{userId}")}";

        try
        {
            var result = await limiter.TryAcquireAsync(key, limit, window);
            context.Response.Headers["RateLimit-Limit"] = limit.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["RateLimit-Remaining"] = Math.Max(limit - result.Count, 0).ToString(CultureInfo.InvariantCulture);

            if (!result.Allowed)
            {
                var retry = Math.Max((int)Math.Ceiling(result.RetryAfter.TotalSeconds), 1);
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter = retry.ToString(CultureInfo.InvariantCulture);
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "about:blank",
                    title = "Too many requests",
                    status = 429,
                    code = "rate_limited",
                    detail = $"Slow down and retry in {retry} seconds."
                });
                return;
            }
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException && o.FailOpenWhenRedisDown)
        {
            logger.LogError(ex, "Rate limiter unavailable; allowing request");
        }

        await next(context);
    }
}

/// <summary>Correlates a request across services: honours a well-formed inbound id, otherwise issues one.</summary>
public sealed class RequestIdMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var inbound = context.Request.Headers["X-Request-Id"].ToString();
        var id = inbound.Length is > 0 and <= 64 && inbound.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? inbound
            : Guid.NewGuid().ToString("N");

        context.Request.Headers["X-Request-Id"] = id;
        context.Response.Headers["X-Request-Id"] = id;
        context.TraceIdentifier = id;
        using (Serilog.Context.LogContext.PushProperty("RequestId", id))
            await next(context);
    }
}
