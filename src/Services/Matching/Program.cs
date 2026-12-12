using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Endpoints;
using ShipForMe.Matching.Services;

const string Service = "matching";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<MatchingDb>();
builder.AddRedis(Service);
builder.AddMessaging<MatchingDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<MatchingDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<OfferService>();
builder.Services.AddScoped<MatchService>();
builder.Services.AddHostedService<OfferExpiryWorker>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapMatchingEndpoints();

await app.RunServiceAsync<MatchingDb>(args);

public partial class Program;
