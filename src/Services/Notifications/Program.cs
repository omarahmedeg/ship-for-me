using FluentValidation;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using MassTransit;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Notifications.Data;
using ShipForMe.Notifications.Endpoints;
using ShipForMe.Notifications.Hubs;
using ShipForMe.Notifications.Services;

const string Service = "notifications";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<NotificationsDb>();
builder.AddRedis(Service);
builder.AddRealtime("sfm-notifications");
builder.AddMessaging<NotificationsDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<NotificationsDb>(Service);

builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<SmsOptions>(builder.Configuration.GetSection("Sms"));
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection("App"));
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

if (!string.IsNullOrWhiteSpace(builder.Configuration["Email:Host"]))
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, LogEmailSender>();

if (string.Equals(builder.Configuration["Sms:Provider"], "twilio", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHttpClient<ISmsSender, TwilioSmsSender>();
else
    builder.Services.AddSingleton<ISmsSender, LogSmsSender>();

builder.Services.Configure<WebPushOptions>(builder.Configuration.GetSection("WebPush"));
if (!string.IsNullOrWhiteSpace(builder.Configuration["WebPush:PublicKey"]) && !string.IsNullOrWhiteSpace(builder.Configuration["WebPush:PrivateKey"]))
{
    builder.Services.AddHttpClient<PushServiceClient>();
    builder.Services.AddTransient<IPushSender>(sp =>
    {
        var o = sp.GetRequiredService<IOptions<WebPushOptions>>().Value;
        var client = sp.GetRequiredService<PushServiceClient>();
        client.DefaultAuthentication = new VapidAuthentication(o.PublicKey, o.PrivateKey) { Subject = o.Subject };
        return new WebPushSender(client, sp.GetRequiredService<ILogger<WebPushSender>>());
    });
}
else
{
    builder.Services.AddSingleton<IPushSender, LogPushSender>();
}
builder.Services.AddScoped<NotificationDispatcher>();
builder.Services.AddHostedService<NotificationCleanupWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapNotificationEndpoints();
app.MapHub<NotificationHub>("/hubs/notifications");

await app.RunServiceAsync<NotificationsDb>(args);

public partial class Program;
