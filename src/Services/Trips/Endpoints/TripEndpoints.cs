using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Trips.Contracts;
using ShipForMe.Trips.Data;
using ShipForMe.Trips.Services;

namespace ShipForMe.Trips.Endpoints;

public static class TripEndpoints
{
    public static void MapTripEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/trips").WithTags("Trips");

        // Public browsing (SEO-friendly): searching and viewing trips needs no account.
        group.MapGet("/", async ([AsParameters] TripSearchQuery query, TripService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SearchAsync(query, ct))).AllowAnonymous();

        group.MapGet("/{id:guid}", async (Guid id, TripService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(id, ct))).AllowAnonymous();

        group.MapGet("/mine", async (ICurrentUser user, TripService service, CancellationToken ct) =>
            TypedResults.Ok(await service.MineAsync(user.RequiredUserId, ct))).RequireAuthorization();

        group.MapPost("/", async (TripRequest req, ICurrentUser user, TripService service, CancellationToken ct) =>
        {
            var trip = await service.CreateAsync(user.RequiredUserId, req, ct);
            return TypedResults.Created($"/trips/{trip.Id}", trip);
        }).WithValidation<TripRequest>().RequireAuthorization();

        group.MapPut("/{id:guid}", async (Guid id, TripRequest req, ICurrentUser user, TripService service, CancellationToken ct) =>
            TypedResults.Ok(await service.UpdateAsync(id, user.RequiredUserId, req, ct)))
            .WithValidation<TripRequest>().RequireAuthorization();

        group.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentUser user, TripService service, CancellationToken ct) =>
        {
            await service.CancelAsync(id, user.RequiredUserId, isStaff: false, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization();

        var admin = app.MapGroup("/admin/trips").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, int? page, int? pageSize, TripsDb db, CancellationToken ct) =>
        {
            var query = from t in db.Trips.AsNoTracking()
                        join tr in db.Travelers.AsNoTracking() on t.TravelerId equals tr.UserId into trs
                        from tr in trs.DefaultIfEmpty()
                        select new { t, tr };
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.t.Status == status);
            return TypedResults.Ok(await query.OrderByDescending(x => x.t.CreatedAt)
                .ToPagedAsync(x => TripService.ToDto(x.t, x.tr ?? new() { UserId = x.t.TravelerId, DisplayName = "Member" }), page, pageSize, ct));
        });

        admin.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentUser user, TripService service, CancellationToken ct) =>
        {
            await service.CancelAsync(id, user.RequiredUserId, isStaff: true, ct);
            return TypedResults.NoContent();
        });
    }
}
