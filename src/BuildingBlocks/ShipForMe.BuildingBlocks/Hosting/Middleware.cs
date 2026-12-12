using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ShipForMe.BuildingBlocks.Hosting;

/// <summary>Adds defensive response headers. These are APIs, so the CSP is fully locked down.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        headers["Cache-Control"] = "no-store";
        return next(context);
    }
}

/// <summary>
/// Replays the original response when a client retries a mutating request with the same
/// <c>Idempotency-Key</c>, and rejects concurrent duplicates with 409. Backed by Redis with a 24h TTL.
/// </summary>
public sealed class IdempotencyMiddleware(RequestDelegate next, IConnectionMultiplexer redis, ILogger<IdempotencyMiddleware> logger)
{
    private const string HeaderName = "Idempotency-Key";
    private const int MaxBodyBytes = 64 * 1024;
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);
    private static readonly HashSet<string> MutatingMethods = ["POST", "PUT", "PATCH", "DELETE"];

    public async Task InvokeAsync(HttpContext context)
    {
        if (!MutatingMethods.Contains(context.Request.Method)
            || !context.Request.Headers.TryGetValue(HeaderName, out var keyValues)
            || string.IsNullOrWhiteSpace(keyValues.ToString())
            || context.Request.Path.StartsWithSegments("/webhooks"))
        {
            await next(context);
            return;
        }

        var key = keyValues.ToString();
        if (key.Length > 128)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Idempotency-Key is too long.");
            return;
        }

        var scope = context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anon";
        var redisKey = $"idem:{scope}:{context.Request.Method}:{context.Request.Path}:{key}";
        var db = redis.GetDatabase();

        // Claim the key. If another request already holds it, either replay or reject.
        var claimed = await db.StringSetAsync(redisKey, "processing", Ttl, When.NotExists);
        if (!claimed)
        {
            var existing = await db.StringGetAsync(redisKey);
            if (existing == "processing")
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsync("A request with this Idempotency-Key is still being processed.");
                return;
            }

            var parts = existing.ToString().Split('|', 3);
            if (parts.Length == 3 && int.TryParse(parts[0], out var status))
            {
                context.Response.StatusCode = status;
                context.Response.Headers["Idempotent-Replay"] = "true";
                if (!string.IsNullOrEmpty(parts[1])) context.Response.ContentType = parts[1];
                await context.Response.WriteAsync(Encoding.UTF8.GetString(Convert.FromBase64String(parts[2])));
                return;
            }
        }

        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
            buffer.Position = 0;
            await buffer.CopyToAsync(original);

            if (context.Response.StatusCode < 500 && buffer.Length <= MaxBodyBytes)
            {
                var payload = $"{context.Response.StatusCode}|{context.Response.ContentType}|{Convert.ToBase64String(buffer.ToArray())}";
                await db.StringSetAsync(redisKey, payload, Ttl);
            }
            else
            {
                await db.KeyDeleteAsync(redisKey);
            }
        }
        catch
        {
            await db.KeyDeleteAsync(redisKey);
            logger.LogDebug("Released idempotency key {Key} after failure", redisKey);
            throw;
        }
        finally
        {
            context.Response.Body = original;
        }
    }
}
