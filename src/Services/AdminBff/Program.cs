using System.Net.Http.Headers;
using System.Text;
using FluentValidation;
using MassTransit;
using Microsoft.Extensions.Options;
using ShipForMe.AdminBff.Data;
using ShipForMe.AdminBff.Endpoints;
using ShipForMe.AdminBff.Services;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Streams;

const string Service = "admin-bff";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<AdminDb>();
builder.AddRedis(Service);
builder.AddMessaging<AdminDb>(Service);
builder.AddEventStream<AdminDb>(Service);

builder.AddStreamConsumer<AuditEvent, AuditStreamHandler>(Topics.Audit, "admin-audit");
builder.AddStreamConsumer<AnalyticsEvent, AnalyticsStreamHandler>(Topics.Analytics, "admin-analytics");

builder.Services.Configure<RabbitManagementOptions>(builder.Configuration.GetSection("RabbitManagement"));
builder.Services.Configure<HealthOptions>(builder.Configuration.GetSection("Health"));
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddScoped<AuditQueries>();
builder.Services.AddScoped<DashboardQueries>();
builder.Services.AddScoped<FeatureFlagService>();

builder.Services.AddHttpClient<DeadLetterService>((sp, client) =>
{
    var o = sp.GetRequiredService<IOptions<RabbitManagementOptions>>().Value;
    if (!string.IsNullOrWhiteSpace(o.Url)) client.BaseAddress = new Uri(o.Url);
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.Username}:{o.Password}")));
});
builder.Services.AddHttpClient("health", c => c.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddScoped<SystemHealthService>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapAdminEndpoints();

await app.RunServiceAsync<AdminDb>(args, async sp =>
{
    using var scope = sp.CreateScope();
    await scope.ServiceProvider.GetRequiredService<FeatureFlagService>().SeedAsync(CancellationToken.None);
});

public partial class Program;
