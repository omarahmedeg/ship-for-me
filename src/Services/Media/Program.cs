using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Media.Data;
using ShipForMe.Media.Endpoints;
using ShipForMe.Media.Services;

const string Service = "media";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<MediaDb>();
builder.AddRedis(Service);
builder.AddMessaging<MediaDb>(Service);
builder.AddEventStream<MediaDb>(Service);

builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.Configure<ScannerOptions>(builder.Configuration.GetSection("Scanner"));
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddSingleton<IObjectStorage, S3ObjectStorage>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["Scanner:Host"]))
{
    builder.Services.AddSingleton<IMalwareScanner, ClamAvScanner>();
}
else if (builder.Environment.IsProduction() && !builder.Configuration.GetValue<bool>("Scanner:AllowNoScanner"))
{
    throw new InvalidOperationException("Scanner:Host (ClamAV) is required in production.");
}
else
{
    builder.Services.AddSingleton<IMalwareScanner, NoopScanner>();
}

builder.Services.AddScoped<MediaService>();
builder.Services.AddHostedService<FileScanWorker>();
builder.Services.AddHostedService<FileCleanupWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapMediaEndpoints();

await app.RunServiceAsync<MediaDb>(args, async sp =>
{
    // The bucket is created on first start (dev/MinIO). In production buckets are provisioned by infrastructure.
    var storage = sp.GetRequiredService<IObjectStorage>();
    try { await storage.EnsureBucketAsync(CancellationToken.None); }
    catch (Exception ex) { sp.GetRequiredService<ILogger<Program>>().LogWarning(ex, "Could not ensure the storage bucket exists"); }
});

public partial class Program;
