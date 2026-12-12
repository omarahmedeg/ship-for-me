using FluentValidation;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Fraud.Services;

namespace ShipForMe.Fraud.Endpoints;

public record ReviewAlertRequest(string? Note, bool Block = false);
public record AddBlockRequest(string Kind, string Value, string Reason, DateTimeOffset? ExpiresAt);

public class AddBlockValidator : AbstractValidator<AddBlockRequest>
{
    public AddBlockValidator()
    {
        RuleFor(x => x.Kind).NotEmpty();
        RuleFor(x => x.Value).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
    }
}

public static class FraudEndpoints
{
    public static void MapFraudEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/admin/fraud").WithTags("Admin").RequireAuthorization(Policies.Staff);

        g.MapGet("/stats", async (FraudService s, CancellationToken ct) => TypedResults.Ok(await s.StatsAsync(ct)));

        g.MapGet("/alerts", async (string? status, string? severity, Guid? userId, int? page, int? pageSize, FraudService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AlertsAsync(status, severity, userId, page, pageSize, ct)));

        g.MapPost("/alerts/{id:guid}/confirm", async (Guid id, ReviewAlertRequest req, ICurrentUser user, FraudService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReviewAsync(id, user.RequiredUserId, true, req.Block, req.Note, ct)));

        g.MapPost("/alerts/{id:guid}/dismiss", async (Guid id, ReviewAlertRequest req, ICurrentUser user, FraudService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReviewAsync(id, user.RequiredUserId, false, false, req.Note, ct)));

        g.MapGet("/users/{userId:guid}", async (Guid userId, FraudService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UserAsync(userId, ct)));

        g.MapGet("/blocklist", async (FraudService s, CancellationToken ct) => TypedResults.Ok(await s.BlockListAsync(ct)));

        g.MapPost("/blocklist", async (AddBlockRequest req, ICurrentUser user, FraudService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AddBlockAsync(user.RequiredUserId, req.Kind, req.Value, req.Reason, req.ExpiresAt, ct)))
            .RequireAuthorization(Policies.Admin).WithValidation<AddBlockRequest>();

        g.MapDelete("/blocklist/{id:guid}", async (Guid id, ICurrentUser user, FraudService s, CancellationToken ct) =>
        {
            await s.RemoveBlockAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization(Policies.Admin);
    }
}
