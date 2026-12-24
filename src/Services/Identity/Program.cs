using FluentValidation;
using MassTransit;
using Microsoft.AspNetCore.Identity;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;
using ShipForMe.Identity.Endpoints;
using ShipForMe.Identity.Services;

const string Service = "identity";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(Service);
builder.AddPostgres<IdentityDb>();
builder.AddRedis(Service);
builder.AddMessaging<IdentityDb>(Service, x => x.AddConsumers(typeof(Program).Assembly));
builder.AddEventStream<IdentityDb>(Service);

builder.Services
    .AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 10;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = true;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<IdentityDb>()
    .AddDefaultTokenProviders();

builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<GoogleSignInService>();
builder.Services.Configure<GoogleOptions>(builder.Configuration.GetSection(GoogleOptions.Section));
builder.Services.AddHttpClient<IGoogleAuthClient, GoogleAuthClient>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<PhoneOtpService>();

var app = builder.Build();
app.UseServiceDefaults();

app.MapAuthEndpoints();
app.MapAccountEndpoints();
app.MapAdminUserEndpoints();

await app.RunServiceAsync<IdentityDb>(args, IdentitySeeder.SeedAsync);

public partial class Program;
