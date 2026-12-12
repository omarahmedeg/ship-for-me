using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Reviews.Data;
using ShipForMe.Reviews.Endpoints;
using ShipForMe.Reviews.Services;

const string Service = "reviews";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<ReviewsDb>();
builder.AddRedis(Service);
builder.AddMessaging<ReviewsDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<ReviewsDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<ReviewService>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapReviewEndpoints();

await app.RunServiceAsync<ReviewsDb>(args);

public partial class Program;
