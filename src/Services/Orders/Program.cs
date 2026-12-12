using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Orders.Data;
using ShipForMe.Orders.Endpoints;
using ShipForMe.Orders.Services;

const string Service = "orders";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<OrdersDb>();
builder.AddRedis(Service); // also persists Data Protection keys so every replica can decrypt handover codes
builder.AddMessaging<OrdersDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<OrdersDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddHostedService<OrderTimerWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapOrderEndpoints();

await app.RunServiceAsync<OrdersDb>(args);

public partial class Program;
