using Microsoft.AspNetCore.HttpOverrides;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Gateway.Middleware;
using ShipForMe.Gateway.Routing;

const string Service = "gateway";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddRedis(Service);

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    // Uploads go straight to object storage with presigned URLs, so API bodies stay small.
    k.Limits.MaxRequestBodySize = 2 * 1024 * 1024;
    k.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
});

// The ingress in front of us appends the real client address; only trust that single hop.
builder.Services.Configure<ForwardedHeadersOptions>(o => o.ForwardLimit = 1);
builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection("Gateway"));

builder.Services
    .AddReverseProxy()
    .LoadFromMemory([.. RouteTable.Routes()], [.. RouteTable.Clusters(builder.Configuration)]);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<RequestIdMiddleware>();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors();
app.UseMiddleware<BlocklistMiddleware>();
app.UseAuthentication();
app.UseMiddleware<RateLimitMiddleware>();

app.MapHealthChecks("/health/live", new() { Predicate = c => c.Tags.Contains("live") });
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") || c.Tags.Contains("live") });
app.MapReverseProxy();

app.Run();

public partial class Program;
