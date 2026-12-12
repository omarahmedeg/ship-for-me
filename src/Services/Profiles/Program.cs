using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Profiles.Data;
using ShipForMe.Profiles.Endpoints;
using ShipForMe.Profiles.Services;

const string Service = "profiles";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<ProfilesDb>();
builder.AddRedis(Service);
builder.AddMessaging<ProfilesDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<ProfilesDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<ProfileService>();

var app = builder.Build();
app.UseServiceDefaults();

app.MapProfileEndpoints();
app.MapKycEndpoints();

await app.RunServiceAsync<ProfilesDb>(args);

public partial class Program;
