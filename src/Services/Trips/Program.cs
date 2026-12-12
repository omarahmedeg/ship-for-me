using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Trips.Data;
using ShipForMe.Trips.Endpoints;
using ShipForMe.Trips.Services;

const string Service = "trips";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<TripsDb>();
builder.AddRedis(Service);
builder.AddMessaging<TripsDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<TripsDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<TripService>();
builder.Services.AddHostedService<TripExpiryWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapTripEndpoints();

await app.RunServiceAsync<TripsDb>(args);

public partial class Program;
