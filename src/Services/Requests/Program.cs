using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Requests.Data;
using ShipForMe.Requests.Endpoints;
using ShipForMe.Requests.Services;

const string Service = "requests";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<RequestsDb>();
builder.AddRedis(Service);
builder.AddMessaging<RequestsDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<RequestsDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<RequestService>();
builder.Services.AddHostedService<RequestExpiryWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapRequestEndpoints();

await app.RunServiceAsync<RequestsDb>(args);

public partial class Program;
