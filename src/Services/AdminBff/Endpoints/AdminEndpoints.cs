using FluentValidation;
using ShipForMe.AdminBff.Services;
using ShipForMe.BuildingBlocks.Common;

namespace ShipForMe.AdminBff.Endpoints;

public class UpsertFlagValidator : AbstractValidator<UpsertFlagRequest>
{
    public UpsertFlagValidator()
    {
        RuleFor(x => x.RolloutPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.Description).MaximumLength(300);
    }
}

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        // Public: the web app reads its feature switches on load. Authenticated users get stable percentage rollouts.
        app.MapGet("/flags", async (ICurrentUser user, FeatureFlagService flags, HttpContext http, CancellationToken ct) =>
        {
            var subject = user.UserId?.ToString() ?? http.Request.Headers["X-Anon-Id"].FirstOrDefault();
            http.Response.Headers.CacheControl = "private, max-age=30";
            return TypedResults.Ok(await flags.EvaluateAsync(subject, ct));
        }).AllowAnonymous().WithTags("Flags");

        var staff = app.MapGroup("/admin").WithTags("Admin").RequireAuthorization(Policies.Staff);
        var admin = app.MapGroup("/admin").WithTags("Admin").RequireAuthorization(Policies.Admin);

        staff.MapGet("/dashboard", async (DashboardQueries q, CancellationToken ct) => TypedResults.Ok(await q.GetAsync(ct)));

        staff.MapGet("/metrics", async (string names, int? days, DashboardQueries q, CancellationToken ct) =>
            TypedResults.Ok(await q.SeriesAsync(names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), days ?? 30, ct)));

        staff.MapGet("/health", async (SystemHealthService h, CancellationToken ct) => TypedResults.Ok(await h.CheckAsync(ct)));

        // The audit trail contains personal data and staff actions: administrators only.
        admin.MapGet("/audit", async (
            Guid? actorId, string? action, string? entityType, string? entityId, DateTimeOffset? from, DateTimeOffset? to,
            int? page, int? pageSize, AuditQueries q, CancellationToken ct) =>
            TypedResults.Ok(await q.SearchAsync(actorId, action, entityType, entityId, from, to, page, pageSize, ct)));

        staff.MapGet("/flags", async (FeatureFlagService f, CancellationToken ct) => TypedResults.Ok(await f.AllAsync(ct)));

        admin.MapPut("/flags/{key}", async (string key, UpsertFlagRequest req, ICurrentUser user, FeatureFlagService f, CancellationToken ct) =>
            TypedResults.Ok(await f.UpsertAsync(key.ToLowerInvariant(), req, user.RequiredUserId, ct))).WithValidation<UpsertFlagRequest>();

        var dlq = admin.MapGroup("/dead-letters");
        dlq.MapGet("/", async (DeadLetterService d, CancellationToken ct) => TypedResults.Ok(await d.ListAsync(ct)));
        dlq.MapGet("/{queue}", async (string queue, int? count, DeadLetterService d, CancellationToken ct) =>
            TypedResults.Ok(await d.PeekAsync(queue, count ?? 5, ct)));
        dlq.MapPost("/{queue}/requeue", async (string queue, int? count, DeadLetterService d, CancellationToken ct) =>
            TypedResults.Ok(new { moved = await d.RequeueAsync(queue, count ?? 20, ct) }));
        dlq.MapDelete("/{queue}", async (string queue, DeadLetterService d, CancellationToken ct) =>
        {
            await d.PurgeAsync(queue, ct);
            return TypedResults.NoContent();
        });
    }
}
