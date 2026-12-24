using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ShipForMe.Identity.Services;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;

namespace ShipForMe.IntegrationTests;

/// <summary>
/// Boots the real Identity service in-process against real PostgreSQL, Redis and RabbitMQ containers.
/// One instance is shared by every test in the collection, so tests use unique e-mail addresses.
/// </summary>
public sealed class IdentityFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private readonly RedisContainer redis = new RedisBuilder("redis:7-alpine").Build();
    private readonly RabbitMqContainer rabbit = new RabbitMqBuilder("rabbitmq:4-alpine").Build();

    private WebApplicationFactory<Program>? factory;

    public HttpClient Client => factory!.CreateClient();
    public IServiceProvider Services => factory!.Services;

    public async Task<int> CountBrokerConnectionsAsync()
    {
        var result = await rabbit.ExecAsync(["rabbitmqctl", "-q", "list_connections", "pid"]);
        return result.Stdout.Split('\n').Count(line => line.StartsWith('<'));
    }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(postgres.StartAsync(), redis.StartAsync(), rabbit.StartAsync());

        // Environment variables are visible to WebApplication.CreateBuilder, which reads them before the host exists.
        var settings = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["ConnectionStrings__Postgres"] = postgres.GetConnectionString(),
            ["ConnectionStrings__Redis"] = redis.GetConnectionString(),
            ["RabbitMq__Host"] = rabbit.Hostname,
            ["RabbitMq__Port"] = rabbit.GetMappedPublicPort(5672).ToString(),
            ["RabbitMq__Username"] = "rabbitmq",
            ["RabbitMq__Password"] = "rabbitmq",
            ["Jwt__SigningKey"] = "integration-tests-signing-key-0123456789abcdef",
            ["Database__AutoMigrate"] = "true",
            ["Identity__RequireConfirmedEmail"] = "false",
            ["Kafka__Enabled"] = "false",
        };
        foreach (var (k, v) in settings) Environment.SetEnvironmentVariable(k, v);

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddScoped<IGoogleAuthClient, FakeGoogle>()));
        _ = factory.Server; // starts the host (runs migrations + seeding)
    }

    public async ValueTask DisposeAsync()
    {
        factory?.Dispose();
        await Task.WhenAll(postgres.DisposeAsync().AsTask(), redis.DisposeAsync().AsTask(), rabbit.DisposeAsync().AsTask());
    }
}

[CollectionDefinition(Name)]
public sealed class IdentityCollection : ICollectionFixture<IdentityFixture>
{
    public const string Name = "identity";
}
