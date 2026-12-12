using FluentValidation;
using MassTransit;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Chat.Data;
using ShipForMe.Chat.Endpoints;
using ShipForMe.Chat.Hubs;
using ShipForMe.Chat.Services;

const string Service = "chat";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<ChatDb>();
builder.AddRedis(Service);
builder.AddRealtime("sfm-chat");
builder.AddMessaging<ChatDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<ChatDb>(Service);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddSingleton<IPresence, RedisPresence>();
builder.Services.AddScoped<ChatService>();

var app = builder.Build();
app.UseServiceDefaults();
app.MapChatEndpoints();
app.MapHub<ChatHub>("/hubs/chat");

await app.RunServiceAsync<ChatDb>(args);

public partial class Program;
