using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Streams;
using ShipForMe.Trips.Contracts;
using ShipForMe.Trips.Data;
using ShipForMe.Trips.Domain;

namespace ShipForMe.Trips.Services;

public sealed class TripService(
    TripsDb db, IPublishEndpoint bus, IStreamOutbox stream, IAuditLog audit, HybridCache cache, TimeProvider clock)
{
    public const string CacheTag = "trips";
    private const int MaxActiveTripsPerUser = 10;

    public async Task<TripDto> CreateAsync(Guid travelerId, TripRequest req, CancellationToken ct)
    {
        var traveler = await db.Travelers.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == travelerId, ct)
                       ?? throw new AppException(403, "account_setup", "Your account is still being set up. Please try again in a moment.");
        if (traveler.IsBlocked) throw new AppException(403, "account_suspended", "This account has been suspended.");
        // Distinct codes (not the generic "forbidden") so the UI can explain what to do and link to verification.
        if (!traveler.KycVerified)
            throw new AppException(403, "kyc_required_trip", "Verify your identity before publishing a trip.");

        var active = await db.Trips.CountAsync(t => t.TravelerId == travelerId && (t.Status == "Active" || t.Status == "Full"), ct);
        if (active >= MaxActiveTripsPerUser)
            throw AppException.Conflict("too_many_trips", $"You can have at most {MaxActiveTripsPerUser} active trips.");

        var trip = Trip.Create(travelerId, req.OriginCountry, req.OriginCity, req.DestinationCountry, req.DestinationCity,
            req.DepartureAt, req.ArrivalAt, req.CapacityKg, req.PricePerKg, req.Currency, req.Notes, clock.GetUtcNow());
        db.Trips.Add(trip);
        await PublishChangeAsync(trip, ct);
        audit.Record("trip.created", "trip", trip.Id.ToString(), actorId: travelerId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
        return ToDto(trip, traveler);
    }

    public async Task<TripDto> UpdateAsync(Guid id, Guid userId, TripRequest req, CancellationToken ct)
    {
        var trip = await RequireOwnedAsync(id, userId, ct);
        trip.Update(req.OriginCountry, req.OriginCity, req.DestinationCountry, req.DestinationCity,
            req.DepartureAt, req.ArrivalAt, req.CapacityKg, req.PricePerKg, req.Currency, req.Notes);
        await PublishChangeAsync(trip, ct);
        audit.Record("trip.updated", "trip", id.ToString(), actorId: userId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
        return ToDto(trip, await GetTravelerAsync(userId, ct));
    }

    public async Task CancelAsync(Guid id, Guid userId, bool isStaff, CancellationToken ct)
    {
        var trip = isStaff
            ? await db.Trips.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw AppException.NotFound("Trip", id)
            : await RequireOwnedAsync(id, userId, ct);

        trip.Cancel();
        await PublishChangeAsync(trip, ct);
        audit.Record("trip.cancelled", "trip", id.ToString(), new { byStaff = isStaff }, userId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
    }

    public async Task<TripDto> GetAsync(Guid id, CancellationToken ct)
    {
        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw AppException.NotFound("Trip", id);
        return ToDto(trip, await GetTravelerAsync(trip.TravelerId, ct));
    }

    public async Task<PagedResult<TripDto>> SearchAsync(TripSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        var key = $"trips:search:{q.OriginCountry}:{q.DestinationCountry}:{q.OriginCity?.ToLowerInvariant()}:{q.DestinationCity?.ToLowerInvariant()}:" +
                  $"{q.From?.UtcDateTime:yyyyMMdd}:{q.To?.UtcDateTime:yyyyMMdd}:{q.MinKg}:{q.MaxPricePerKg}:{q.VerifiedOnly}:{q.Sort}:{page}:{size}";

        // Anonymous browsing is the hottest read path; serve the first pages from cache for 30 seconds.
        if (page > 3)
            return await ExecuteSearchAsync(q, ct);

        return await cache.GetOrCreateAsync(key,
            async token => await ExecuteSearchAsync(q, token),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(30), LocalCacheExpiration = TimeSpan.FromSeconds(15) },
            [CacheTag], ct);
    }

    private async Task<PagedResult<TripDto>> ExecuteSearchAsync(TripSearchQuery q, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var query = db.Trips.AsNoTracking().Where(t => t.Status == "Active" && t.DepartureAt > now);

        if (!string.IsNullOrWhiteSpace(q.OriginCountry)) { var c = q.OriginCountry.ToUpperInvariant(); query = query.Where(t => t.OriginCountry == c); }
        if (!string.IsNullOrWhiteSpace(q.DestinationCountry)) { var c = q.DestinationCountry.ToUpperInvariant(); query = query.Where(t => t.DestinationCountry == c); }
        if (!string.IsNullOrWhiteSpace(q.OriginCity)) { var c = $"%{q.OriginCity.Trim()}%"; query = query.Where(t => EF.Functions.ILike(t.OriginCity, c)); }
        if (!string.IsNullOrWhiteSpace(q.DestinationCity)) { var c = $"%{q.DestinationCity.Trim()}%"; query = query.Where(t => EF.Functions.ILike(t.DestinationCity, c)); }
        if (q.From is { } from) query = query.Where(t => t.DepartureAt >= from);
        if (q.To is { } to) query = query.Where(t => t.DepartureAt <= to);
        if (q.MinKg is { } minKg) query = query.Where(t => t.AvailableKg >= minKg);
        if (q.MaxPricePerKg is { } maxPrice) query = query.Where(t => t.PricePerKg <= maxPrice);

        var joined = from t in query
                     join tr in db.Travelers.AsNoTracking() on t.TravelerId equals tr.UserId
                     where !tr.IsBlocked && (q.VerifiedOnly != true || tr.KycVerified)
                     select new { t, tr };

        var ordered = q.Sort switch
        {
            "price" => joined.OrderBy(x => x.t.PricePerKg).ThenBy(x => x.t.DepartureAt),
            "trust" => joined.OrderByDescending(x => x.tr.TrustScore).ThenBy(x => x.t.DepartureAt),
            "newest" => joined.OrderByDescending(x => x.t.CreatedAt),
            _ => joined.OrderBy(x => x.t.DepartureAt)
        };

        return await ordered.ToPagedAsync(x => ToDto(x.t, x.tr), q.Page, q.PageSize, ct);
    }

    public async Task<List<TripDto>> MineAsync(Guid userId, CancellationToken ct)
    {
        var trips = await db.Trips.AsNoTracking().Where(t => t.TravelerId == userId)
            .OrderByDescending(t => t.CreatedAt).Take(200).ToListAsync(ct);
        var traveler = await GetTravelerAsync(userId, ct);
        return trips.Select(t => ToDto(t, traveler)).ToList();
    }

    /// <summary>Publishes the integration event (RabbitMQ) and the search-index event (Kafka) for a trip change.</summary>
    public async Task PublishChangeAsync(Trip trip, CancellationToken ct = default)
    {
        await bus.Publish(trip.ToEvent(), ct);
        stream.Enqueue(Topics.SearchIndex, $"trip:{trip.Id}", new SearchDocumentChanged(
            "trip", trip.Id.ToString(), trip.Status is "Cancelled" or "Expired",
            System.Text.Json.JsonSerializer.Serialize(new { trip.OriginCountry, trip.OriginCity, trip.DestinationCountry, trip.DestinationCity, trip.DepartureAt, trip.AvailableKg, trip.PricePerKg, trip.Currency, trip.Status }, StreamJson.Options),
            clock.GetUtcNow()));
    }

    private async Task<Trip> RequireOwnedAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var trip = await db.Trips.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw AppException.NotFound("Trip", id);
        if (trip.TravelerId != userId) throw AppException.Forbidden("This trip belongs to another traveler.");
        return trip;
    }

    private async Task<TravelerInfo> GetTravelerAsync(Guid userId, CancellationToken ct) =>
        await db.Travelers.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == userId, ct)
        ?? new TravelerInfo { UserId = userId, DisplayName = "Member" };

    public static TripDto ToDto(Trip t, TravelerInfo tr) => new(
        t.Id, new TravelerSummary(tr.UserId, tr.DisplayName, tr.KycVerified, tr.TrustScore, tr.AverageRating, tr.RatingCount, tr.CompletedOrders),
        t.OriginCountry, t.OriginCity, t.DestinationCountry, t.DestinationCity, t.DepartureAt, t.ArrivalAt,
        t.TotalCapacityKg, t.AvailableKg, t.PricePerKg, t.Currency, t.Notes, t.Status, t.CreatedAt);
}
