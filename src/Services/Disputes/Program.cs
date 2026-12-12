using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Disputes.Data;
using ShipForMe.Disputes.Endpoints;
using ShipForMe.Disputes.Services;

const string Service = "disputes";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<DisputesDb>();
builder.AddRedis(Service);
builder.AddMessaging<DisputesDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<DisputesDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<DisputeService>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapDisputeEndpoints();

await app.RunServiceAsync<DisputesDb>(args);

public partial class Program;
