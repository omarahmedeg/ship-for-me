using Yarp.ReverseProxy.Configuration;

namespace ShipForMe.Gateway.Routing;

/// <summary>
/// The public API surface. Clients call <c>/api/v1/{prefix}/...</c>; the gateway strips <c>/api/v1</c> and forwards
/// to the owning service, so a service sees the same path it maps internally. SignalR hubs live at <c>/hubs/*</c>.
/// Cluster addresses come from configuration (<c>Services:{name}</c>).
/// </summary>
public static class RouteTable
{
    public const string ApiPrefix = "/api/v1";

    // service -> path prefixes that service owns
    private static readonly (string Service, string[] Prefixes)[] Map =
    [
        ("identity",      ["auth", "account", "admin/users"]),
        ("profiles",      ["profiles", "kyc", "admin/kyc"]),
        ("trips",         ["trips", "admin/trips"]),
        ("requests",      ["requests", "admin/requests"]),
        ("matching",      ["offers", "matches", "admin/offers"]),
        ("orders",        ["orders", "admin/orders"]),
        ("payments",      ["payments", "wallet", "payouts", "webhooks", "admin/payments", "admin/payouts", "admin/finance"]),
        ("notifications", ["notifications"]),
        ("media",         ["files"]),
        ("reviews",       ["reviews", "admin/reviews"]),
        ("disputes",      ["disputes", "admin/disputes"]),
        ("chat",          ["chat", "admin/chat"]),
        ("fraud",         ["admin/fraud"]),
        ("adminbff",      ["flags", "admin/dashboard", "admin/metrics", "admin/health", "admin/audit", "admin/flags", "admin/dead-letters"])
    ];

    // The gateway owns CORS. Drop whatever the upstream added so browsers never see duplicated headers.
    private static readonly IReadOnlyDictionary<string, string>[] CorsStrip =
    [
        new Dictionary<string, string> { ["ResponseHeaderRemove"] = "Access-Control-Allow-Origin" },
        new Dictionary<string, string> { ["ResponseHeaderRemove"] = "Access-Control-Allow-Credentials" },
        new Dictionary<string, string> { ["ResponseHeaderRemove"] = "Access-Control-Expose-Headers" }
    ];

    private static readonly (string Service, string Hub)[] Hubs =
    [
        ("chat", "chat"),
        ("notifications", "notifications")
    ];

    public static IReadOnlyList<RouteConfig> Routes()
    {
        var routes = new List<RouteConfig>();

        foreach (var (service, prefixes) in Map)
            foreach (var prefix in prefixes)
                routes.Add(new RouteConfig
                {
                    RouteId = $"{service}:{prefix}",
                    ClusterId = service,
                    Match = new RouteMatch { Path = $"{ApiPrefix}/{prefix}/{{**rest}}" },
                    Transforms =
                    [
                        new Dictionary<string, string> { ["PathRemovePrefix"] = ApiPrefix },
                        .. CorsStrip
                    ]
                });

        foreach (var (service, hub) in Hubs)
            routes.Add(new RouteConfig
            {
                RouteId = $"{service}:hub:{hub}",
                ClusterId = service,
                Match = new RouteMatch { Path = $"/hubs/{hub}/{{**rest}}" },
                Transforms = CorsStrip
                // No Timeout is set: YARP applies none unless a timeout policy is configured, so sockets stay open.
            });

        return routes;
    }

    public static IReadOnlyList<ClusterConfig> Clusters(IConfiguration config)
    {
        var clusters = new List<ClusterConfig>();
        foreach (var service in Map.Select(m => m.Service))
        {
            var address = config[$"Services:{service}"];
            if (string.IsNullOrWhiteSpace(address))
                throw new InvalidOperationException($"Services:{service} is not configured.");

            clusters.Add(new ClusterConfig
            {
                ClusterId = service,
                Destinations = new Dictionary<string, DestinationConfig> { ["primary"] = new() { Address = address.TrimEnd('/') + "/" } },
                HealthCheck = new HealthCheckConfig
                {
                    Passive = new PassiveHealthCheckConfig { Enabled = true, Policy = "TransportFailureRate", ReactivationPeriod = TimeSpan.FromSeconds(15) }
                },
                HttpRequest = new Yarp.ReverseProxy.Forwarder.ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(60) }
            });
        }
        return clusters;
    }
}
