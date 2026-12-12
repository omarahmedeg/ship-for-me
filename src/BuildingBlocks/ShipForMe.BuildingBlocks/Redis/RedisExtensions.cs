using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace ShipForMe.BuildingBlocks.Redis;

public static class RedisExtensions
{
    /// <summary>
    /// Registers the shared Redis connection plus everything built on it: HybridCache (L1 memory + L2 Redis),
    /// sliding-window rate limiter, distributed locks, token denylist, risk-score store and shared Data Protection keys.
    /// </summary>
    public static WebApplicationBuilder AddRedis(this WebApplicationBuilder builder, string serviceName)
    {
        var connectionString = builder.Configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");

        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;
        options.ClientName = serviceName;
        options.ConnectRetry = 5;

        var services = builder.Services;
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));

        services.AddStackExchangeRedisCache(o =>
        {
            o.Configuration = connectionString;
            o.InstanceName = $"{serviceName}:";
        });
        services.AddHybridCache(o =>
        {
            o.DefaultEntryOptions = new Microsoft.Extensions.Caching.Hybrid.HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(5),
                LocalCacheExpiration = TimeSpan.FromMinutes(1)
            };
        });

        services.AddSingleton<IRateLimiter, RedisRateLimiter>();
        services.AddSingleton<IDistributedLock, RedisDistributedLock>();
        services.AddSingleton<ITokenDenylist, RedisTokenDenylist>();
        services.AddSingleton<IRiskScoreStore, RedisRiskScoreStore>();

        // Shared Data Protection keys so every replica can validate tokens issued by another (e.g. Identity email tokens).
        services.AddDataProtection().SetApplicationName("shipforme");
        services.AddOptions<KeyManagementOptions>().Configure<IConnectionMultiplexer>((o, mux) =>
            o.XmlRepository = new RedisXmlRepository(() => mux.GetDatabase(), "shipforme:dataprotection-keys"));

        services.AddHealthChecks().AddRedis(connectionString, name: "redis", tags: ["ready"]);
        return builder;
    }
}
