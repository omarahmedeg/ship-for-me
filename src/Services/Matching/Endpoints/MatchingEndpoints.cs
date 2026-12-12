using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Matching.Contracts;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Domain;
using ShipForMe.Matching.Services;

namespace ShipForMe.Matching.Endpoints;

public static class MatchingEndpoints
{
    public static void MapMatchingEndpoints(this IEndpointRouteBuilder app)
    {
        var offers = app.MapGroup("/offers").WithTags("Offers").RequireAuthorization();

        offers.MapPost("/", async (CreateOfferRequest req, ICurrentUser user, OfferService service, CancellationToken ct) =>
        {
            var offer = await service.CreateAsync(user.RequiredUserId, req, ct);
            return TypedResults.Created($"/offers/{offer.Id}", offer);
        }).WithValidation<CreateOfferRequest>();

        offers.MapGet("/mine", async (string? role, string? status, int? page, int? pageSize, ICurrentUser user, OfferService service, CancellationToken ct) =>
            TypedResults.Ok(await service.MineAsync(user.RequiredUserId, role, status, page, pageSize, ct)));

        offers.MapGet("/{id:guid}", async (Guid id, ICurrentUser user, OfferService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        offers.MapGet("/{id:guid}/history", async (Guid id, ICurrentUser user, OfferService service, CancellationToken ct) =>
            TypedResults.Ok(await service.HistoryAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        offers.MapPost("/{id:guid}/counter", async (Guid id, CounterOfferRequest req, ICurrentUser user, OfferService service, CancellationToken ct) =>
            TypedResults.Ok(await service.CounterAsync(id, user.RequiredUserId, req, ct))).WithValidation<CounterOfferRequest>();

        offers.MapPost("/{id:guid}/accept", async (Guid id, ICurrentUser user, OfferService service, CancellationToken ct) =>
            TypedResults.Ok(await service.AcceptAsync(id, user.RequiredUserId, ct)));

        offers.MapPost("/{id:guid}/reject", async (Guid id, ICurrentUser user, OfferService service, CancellationToken ct) =>
        {
            await service.RejectAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });

        offers.MapPost("/{id:guid}/withdraw", async (Guid id, ICurrentUser user, OfferService service, CancellationToken ct) =>
        {
            await service.WithdrawAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });

        var matches = app.MapGroup("/matches").WithTags("Matches").RequireAuthorization();

        matches.MapGet("/trips/{tripId:guid}/requests", async (Guid tripId, ICurrentUser user, MatchService service, CancellationToken ct) =>
            TypedResults.Ok(await service.RequestsForTripAsync(tripId, user.RequiredUserId, ct)));

        matches.MapGet("/requests/{requestId:guid}/trips", async (Guid requestId, ICurrentUser user, MatchService service, CancellationToken ct) =>
            TypedResults.Ok(await service.TripsForRequestAsync(requestId, user.RequiredUserId, ct)));

        var admin = app.MapGroup("/admin/offers").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, int? page, int? pageSize, MatchingDb db, CancellationToken ct) =>
        {
            var query = db.Offers.AsNoTracking().AsQueryable();
            if (Enum.TryParse<OfferStatus>(status, true, out var parsed)) query = query.Where(o => o.Status == parsed);
            return TypedResults.Ok(await query.OrderByDescending(o => o.UpdatedAt)
                .ToPagedAsync(o => OfferService.ToDto(o, null, null, Guid.Empty), page, pageSize, ct));
        });
    }
}
