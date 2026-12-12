using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Endpoints;
using ShipForMe.Payments.Services;

const string Service = "payments";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<PaymentsDb>();
builder.AddRedis(Service);
builder.AddMessaging<PaymentsDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<PaymentsDb>(Service);

builder.Services.Configure<PaymentsOptions>(builder.Configuration.GetSection("Payments"));
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

var provider = builder.Configuration["Payments:Provider"] ?? "fake";
if (provider.Equals("stripe", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IPaymentProvider, StripePaymentProvider>();
else if (builder.Environment.IsProduction())
    throw new InvalidOperationException("Payments:Provider must be 'stripe' in production.");
else
    builder.Services.AddSingleton<IPaymentProvider, FakePaymentProvider>();

builder.Services.AddScoped<LedgerService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<WalletService>();
builder.Services.AddScoped<FinanceService>();
builder.Services.AddScoped<StripeWebhookHandler>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapPaymentEndpoints();

await app.RunServiceAsync<PaymentsDb>(args);

public partial class Program;
