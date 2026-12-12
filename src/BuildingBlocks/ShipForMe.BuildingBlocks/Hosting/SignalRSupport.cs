using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace ShipForMe.BuildingBlocks.Hosting;

/// <summary>Maps SignalR users to the JWT "sub" claim (inbound claim mapping is disabled platform-wide).</summary>
public sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst("sub")?.Value;
}

public static class SignalRExtensions
{
    /// <summary>SignalR with a Redis backplane so every replica can reach every connected user.</summary>
    public static WebApplicationBuilder AddRealtime(this WebApplicationBuilder builder, string channelPrefix)
    {
        var redis = builder.Configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");

        builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
        builder.Services.AddSignalR(o =>
            {
                o.MaximumReceiveMessageSize = 32 * 1024;
                o.EnableDetailedErrors = builder.Environment.IsDevelopment();
                o.KeepAliveInterval = TimeSpan.FromSeconds(15);
            })
            .AddStackExchangeRedis(redis, o => o.Configuration.ChannelPrefix = RedisChannel.Literal(channelPrefix));
        return builder;
    }
}
