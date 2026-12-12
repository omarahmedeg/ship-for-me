using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Orders.Contracts;
using ShipForMe.Orders.Data;
using ShipForMe.Orders.Services;

namespace ShipForMe.Orders.Endpoints;

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/orders").WithTags("Orders").RequireAuthorization();

        g.MapGet("/mine", async (string? role, string? status, int? page, int? pageSize, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MineAsync(user.RequiredUserId, role, status, page, pageSize, ct)));

        g.MapGet("/{id:guid}", async (Guid id, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        g.MapGet("/{id:guid}/handover-code", async (Guid id, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetHandoverCodeAsync(id, user.RequiredUserId, ct)));

        // traveler
        g.MapPost("/{id:guid}/purchased", async (Guid id, MarkPurchasedRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MarkPurchasedAsync(id, user.RequiredUserId, req, ct))).WithValidation<MarkPurchasedRequest>();

        g.MapPost("/{id:guid}/in-transit", async (Guid id, MarkInTransitRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MarkInTransitAsync(id, user.RequiredUserId, req, ct))).WithValidation<MarkInTransitRequest>();

        g.MapPost("/{id:guid}/verify-handover", async (Guid id, VerifyHandoverRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.VerifyHandoverAsync(id, user.RequiredUserId, req.Code, ct))).WithValidation<VerifyHandoverRequest>();

        // requester
        g.MapPost("/{id:guid}/confirm", async (Guid id, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ConfirmAsync(id, user.RequiredUserId, ct)));

        // either party
        g.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CancelAsync(id, user.RequiredUserId, false, req.Reason, ct))).WithValidation<CancelOrderRequest>();

        var admin = app.MapGroup("/admin/orders").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, Guid? userId, int? page, int? pageSize, OrdersDb db, CancellationToken ct) =>
        {
            var query = db.Orders.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(o => o.Status == status);
            if (userId is { } u) query = query.Where(o => o.TravelerId == u || o.RequesterId == u);
            return TypedResults.Ok(await query.OrderByDescending(o => o.UpdatedAt)
                .ToPagedAsync(o => OrderService.ToDto(o, Guid.Empty), page, pageSize, ct));
        });

        admin.MapGet("/{id:guid}", async (Guid id, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(id, user.RequiredUserId, true, ct)));

        admin.MapPost("/{id:guid}/hold", async (Guid id, AdminReasonRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AdminHoldAsync(id, user.RequiredUserId, req.Reason, ct))).WithValidation<AdminReasonRequest>();

        admin.MapPost("/{id:guid}/release-hold", async (Guid id, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReleaseHoldAsync(id, user.RequiredUserId, ct)));

        admin.MapPost("/{id:guid}/cancel", async (Guid id, AdminReasonRequest req, ICurrentUser user, OrderService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CancelAsync(id, user.RequiredUserId, true, req.Reason, ct))).WithValidation<AdminReasonRequest>();
    }
}
