using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Streams;
using ShipForMe.Fraud.Data;
using ShipForMe.Fraud.Endpoints;
using ShipForMe.Fraud.Services;

const string Service = "fraud";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<FraudDb>();
builder.AddRedis(Service);
builder.AddMessaging<FraudDb>(Service);
builder.AddEventStream<FraudDb>(Service);

// The fraud signal stream is the engine's input (requires Kafka:Enabled=true to receive anything).
builder.AddStreamConsumer<FraudSignal, FraudSignalHandler>(Topics.FraudSignals, "fraud-engine");

builder.Services.Configure<FraudOptions>(builder.Configuration.GetSection("Fraud"));
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAccountAge, RedisAccountAge>();
builder.Services.AddSingleton<IRedisBlocklist, RedisBlocklist>();
builder.Services.AddScoped<RuleEngine>();
builder.Services.AddScoped<FraudService>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapFraudEndpoints();

await app.RunServiceAsync<FraudDb>(args);

public partial class Program;
