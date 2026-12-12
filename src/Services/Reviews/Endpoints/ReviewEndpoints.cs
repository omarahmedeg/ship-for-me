using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Reviews.Services;

namespace ShipForMe.Reviews.Endpoints;

public static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/reviews").WithTags("Reviews");

        g.MapPost("/", async (SubmitReviewRequest req, ICurrentUser user, ReviewService s, CancellationToken ct) =>
            TypedResults.Created($"/reviews/orders/{req.OrderId}", await s.SubmitAsync(user.RequiredUserId, req, ct)))
            .RequireAuthorization().WithValidation<SubmitReviewRequest>();

        g.MapGet("/orders/{orderId:guid}", async (Guid orderId, ICurrentUser user, ReviewService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ForOrderAsync(orderId, user.RequiredUserId, ct))).RequireAuthorization();

        // Public: reputation is visible before signing in.
        g.MapGet("/users/{userId:guid}", async (Guid userId, string? role, int? page, int? pageSize, ReviewService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ForUserAsync(userId, role, page, pageSize, ct))).AllowAnonymous();

        g.MapGet("/users/{userId:guid}/summary", async (Guid userId, ReviewService s, CancellationToken ct) =>
            TypedResults.Ok(await s.SummaryAsync(userId, ct))).AllowAnonymous();

        var admin = app.MapGroup("/admin/reviews").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (bool? hidden, int? page, int? pageSize, ReviewService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AdminListAsync(hidden, page, pageSize, ct)));

        admin.MapPost("/{id:guid}/hide", async (Guid id, ICurrentUser user, ReviewService s, CancellationToken ct) =>
        {
            await s.SetHiddenAsync(id, true, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });

        admin.MapPost("/{id:guid}/unhide", async (Guid id, ICurrentUser user, ReviewService s, CancellationToken ct) =>
        {
            await s.SetHiddenAsync(id, false, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });
    }
}
