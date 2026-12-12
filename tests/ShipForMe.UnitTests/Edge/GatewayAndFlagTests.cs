using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using ShipForMe.AdminBff.Services;
using ShipForMe.Gateway.Routing;

namespace ShipForMe.UnitTests.Edge;

public class RouteTableTests
{
    private static IConfiguration Config(params string[] skip) => new ConfigurationBuilder()
        .AddInMemoryCollection(new[]
            {
                "identity", "profiles", "trips", "requests", "matching", "orders", "payments", "notifications", "media",
                "reviews", "disputes", "chat", "fraud", "adminbff"
            }
            .Where(s => !skip.Contains(s))
            .ToDictionary(s => $"Services:{s}", string? (s) => $"http://{s}:8080"))
        .Build();

    [Fact]
    public void Every_route_points_at_an_existing_cluster()
    {
        var clusters = RouteTable.Clusters(Config()).Select(c => c.ClusterId).ToHashSet();
        foreach (var route in RouteTable.Routes())
            clusters.ShouldContain(route.ClusterId!, $"route {route.RouteId}");
    }

    [Fact]
    public void Route_ids_and_paths_are_unique()
    {
        var routes = RouteTable.Routes();
        routes.Select(r => r.RouteId).Distinct().Count().ShouldBe(routes.Count);
        routes.Select(r => r.Match.Path).Distinct().Count().ShouldBe(routes.Count);
    }

    [Fact]
    public void Missing_service_address_fails_fast_at_startup()
    {
        Should.Throw<InvalidOperationException>(() => RouteTable.Clusters(Config("payments")));
    }

    [Fact]
    public void Admin_routes_never_leak_into_public_prefixes()
    {
        foreach (var route in RouteTable.Routes().Where(r => r.Match.Path!.Contains("/admin/")))
            route.Match.Path.ShouldStartWith("/api/v1/admin/");
    }

    [Fact]
    public void Hubs_have_no_request_timeout_so_sockets_stay_open()
    {
        RouteTable.Routes().Where(r => r.Match.Path!.StartsWith("/hubs/")).ShouldAllBe(r => r.Timeout == null);
    }

    [Fact]
    public async Task Route_table_passes_yarp_validation()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddLogging();
        services.AddRouting();
        services.AddReverseProxy();
        using var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<Yarp.ReverseProxy.Configuration.IConfigValidator>();

        foreach (var route in RouteTable.Routes())
            (await validator.ValidateRouteAsync(route)).ShouldBeEmpty($"route {route.RouteId}");
        foreach (var cluster in RouteTable.Clusters(Config()))
            (await validator.ValidateClusterAsync(cluster)).ShouldBeEmpty($"cluster {cluster.ClusterId}");
    }}

public class FeatureFlagRolloutTests
{
    private static FlagDto Flag(bool enabled, int percent) => new("k", null, enabled, percent, DateTimeOffset.UtcNow);

    [Fact]
    public void Disabled_flag_is_off_for_everyone()
    {
        FeatureFlagService.IsOn(Flag(false, 100), "u1").ShouldBeFalse();
    }

    [Fact]
    public void Fully_rolled_out_flag_is_on_even_for_anonymous()
    {
        FeatureFlagService.IsOn(Flag(true, 100), null).ShouldBeTrue();
    }

    [Fact]
    public void Partial_rollout_is_off_for_anonymous_callers()
    {
        FeatureFlagService.IsOn(Flag(true, 50), null).ShouldBeFalse();
        FeatureFlagService.IsOn(Flag(true, 0), "u1").ShouldBeFalse();
    }

    [Fact]
    public void Rollout_is_stable_per_user()
    {
        var flag = Flag(true, 50);
        var first = FeatureFlagService.IsOn(flag, "user-42");
        for (var i = 0; i < 20; i++) FeatureFlagService.IsOn(flag, "user-42").ShouldBe(first);
    }

    [Fact]
    public void Rollout_percentage_is_roughly_respected()
    {
        var flag = Flag(true, 30);
        var on = Enumerable.Range(0, 5000).Count(i => FeatureFlagService.IsOn(flag, $"user-{i}"));
        on.ShouldBeInRange(1200, 1800);
    }
}

