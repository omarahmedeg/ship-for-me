using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ShipForMe.BuildingBlocks.Messaging;

public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public ushort Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public bool UseTls { get; set; }
    public bool QuorumQueues { get; set; }
}

public static class MessagingExtensions
{
    /// <summary>
    /// RabbitMQ + MassTransit with the transactional EF Core outbox and inbox (PostgreSQL).
    /// <list type="bullet">
    /// <item>Publishing inside a request/consumer is atomic with the service's own database write.</item>
    /// <item>Consumers are idempotent through the inbox (duplicate message ids are discarded).</item>
    /// <item>Failed messages retry with exponential backoff and then land in the <c>_error</c> queue.</item>
    /// </list>
    /// Each consumer gets its own queue prefixed with the service name, so every service receives every event.
    /// </summary>
    public static WebApplicationBuilder AddMessaging<TDb>(
        this WebApplicationBuilder builder, string serviceName, Action<IBusRegistrationConfigurator>? configure = null)
        where TDb : DbContext
    {
        var options = builder.Configuration.GetSection(RabbitMqOptions.Section).Get<RabbitMqOptions>() ?? new RabbitMqOptions();

        builder.Services.AddMassTransit(x =>
        {
            // MassTransit reports the state of the connection it already holds. Do not add a check that opens its own
            // connection: probes run every few seconds and each leaked connection reconnects forever, which takes the broker down.
            // A broker outage only degrades a service (publishes wait in the outbox), so it must not fail readiness and
            // take sign-in and browsing offline.
            x.ConfigureHealthCheckOptions(o => o.MinimalFailureStatus = HealthStatus.Degraded);

            x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(serviceName, includeNamespace: false));

            x.AddEntityFrameworkOutbox<TDb>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox();
                o.QueryDelay = TimeSpan.FromSeconds(1);
                o.DuplicateDetectionWindow = TimeSpan.FromDays(1);
            });

            // Every consumer endpoint runs through the inbox + outbox so handling is exactly-once in effect.
            x.AddConfigureEndpointsCallback((context, _, cfg) =>
            {
                cfg.UseMessageRetry(r => r.Exponential(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2)));
                cfg.UseEntityFrameworkOutbox<TDb>(context);
            });

            configure?.Invoke(x);

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(options.Host, options.Port, options.VirtualHost, h =>
                {
                    h.Username(options.Username);
                    h.Password(options.Password);
                    if (options.UseTls) h.UseSsl(s => s.Protocol = System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13);
                });

                cfg.PrefetchCount = 16;
                cfg.ConfigureEndpoints(context);
            });
        });

        builder.Services.AddOptionsWithValidateOnStart<MassTransitHostOptions>()
            // No StartTimeout: when it elapses the bus gives up for good, so a service that boots during a broker outage would
            // never publish or consume again. Without it the bus keeps retrying in the background.
            .Configure(o => o.WaitUntilStarted = false);

        return builder;
    }
}
