using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShipForMe.BuildingBlocks.Messaging;

namespace ShipForMe.BuildingBlocks.Persistence;

public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; protected set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; protected set; } = DateTimeOffset.UtcNow;

    protected void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}

public static class PersistenceExtensions
{
    /// <summary>
    /// Registers a PostgreSQL <see cref="DbContext"/> (one database per service) and its readiness check.
    /// Retrying execution strategies are intentionally not enabled: they are incompatible with the MassTransit
    /// transactional outbox, which owns the transaction.
    /// </summary>
    public static WebApplicationBuilder AddPostgres<TDb>(this WebApplicationBuilder builder) where TDb : DbContext
    {
        var cs = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");

        builder.Services.AddDbContext<TDb>(o => o
            .UseNpgsql(cs, npg => npg.CommandTimeout(30))
            .EnableDetailedErrors(builder.Environment.IsDevelopment())
            .EnableSensitiveDataLogging(false));

        builder.Services.AddHealthChecks().AddNpgSql(cs, name: "postgres", tags: ["ready"]);
        return builder;
    }

    /// <summary>Maps the MassTransit outbox/inbox tables and the Kafka stream outbox into a service model.</summary>
    public static ModelBuilder AddMessagingTables(this ModelBuilder modelBuilder)
    {
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
        modelBuilder.AddStreamOutbox();
        return modelBuilder;
    }

    /// <summary>
    /// Standard host entry point. Supports <c>--migrate</c> (apply migrations then exit — used by the Kubernetes
    /// migration job) and <c>Database:AutoMigrate</c> for local development.
    /// </summary>
    public static async Task RunServiceAsync<TDb>(
        this WebApplication app, string[] args, Func<IServiceProvider, Task>? seed = null) where TDb : DbContext
    {
        var migrateOnly = args.Contains("--migrate");
        var autoMigrate = app.Configuration.GetValue("Database:AutoMigrate", app.Environment.IsDevelopment());

        if (migrateOnly || autoMigrate)
        {
            using (var scope = app.Services.CreateScope())
            {
                var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Migrations");
                var db = scope.ServiceProvider.GetRequiredService<TDb>();
                logger.LogInformation("Applying database migrations for {Context}", typeof(TDb).Name);
                await db.Database.MigrateAsync();
            }

            // Seed reference data once the schema exists (idempotent seeders only).
            if (seed is not null) await seed(app.Services);
        }

        if (migrateOnly) return;
        await app.RunAsync();
    }
}
