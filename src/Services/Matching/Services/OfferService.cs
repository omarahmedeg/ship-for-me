using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Streams;
using ShipForMe.Matching.Contracts;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Domain;

namespace ShipForMe.Matching.Services;

public sealed class OfferService(
    MatchingDb db, IPublishEndpoint bus, IDistributedLock locks, IAuditLog audit, IFraudSignals fraud,
    IAnalytics analytics, TimeProvider clock)
{
    // ---------------------------------------------------------------- create

    public async Task<OfferDto> CreateAsync(Guid userId, CreateOfferRequest req, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.TripId == req.TripId, ct)
                   ?? throw AppException.NotFound("Trip", req.TripId);
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == req.RequestId, ct)
                      ?? throw AppException.NotFound("Request", req.RequestId);

        if (userId != trip.TravelerId && userId != request.RequesterId)
            throw AppException.Forbidden("You must own either the trip or the request to make an offer.");
        if (trip.TravelerId == request.RequesterId)
            throw AppException.BadRequest("self_offer", "You cannot make an offer between your own trip and request.");

        EnsureMatchable(trip, request, now);
        await EnsureNotBlockedAsync(trip.TravelerId, request.RequesterId, ct);

        // Fraud: a burst of offers from one account is a classic spam or scam pattern.
        fraud.Emit(FraudSignalTypes.OfferCreated, userId, req.Reward);

        var offer = Offer.Create(trip.TripId, request.RequestId, trip.TravelerId, request.RequesterId,
            userId, req.Reward, trip.Currency, req.Message, now);
        db.Offers.Add(offer);

        await bus.Publish(new OfferCreated(offer.Id, offer.TripId, offer.RequestId, offer.TravelerId, offer.RequesterId,
            userId, offer.Reward, offer.Currency, offer.Message), ct);
        await NotifyCounterpartyAsync(offer, userId, "offer.received", ct);
        audit.Record("offer.created", "offer", offer.Id.ToString(), new { offer.Reward }, userId);
        analytics.Track("offer.created", userId, amount: offer.Reward, currency: offer.Currency);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("offer_exists", "There is already an open negotiation for this trip and request.");
        }

        return ToDto(offer, trip, request, userId);
    }

    // ---------------------------------------------------------------- respond

    public async Task<OfferDto> CounterAsync(Guid offerId, Guid userId, CounterOfferRequest req, CancellationToken ct)
    {
        var offer = await LoadAsync(offerId, ct);
        offer.Counter(userId, req.Reward, req.Message, clock.GetUtcNow());

        await bus.Publish(new OfferCountered(offer.Id, offer.TripId, offer.RequestId, offer.TravelerId, offer.RequesterId,
            userId, offer.Reward, offer.Currency, offer.Message), ct);
        await NotifyCounterpartyAsync(offer, userId, "offer.countered", ct);
        audit.Record("offer.countered", "offer", offerId.ToString(), new { offer.Reward }, userId);

        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(offer, userId, ct);
    }

    /// <summary>
    /// Accepting commits capacity and the request to one counterparty, so it runs under a lock on the request:
    /// two competing offers can never both be accepted. The loser is told the request is no longer available.
    /// </summary>
    public async Task<OfferDto> AcceptAsync(Guid offerId, Guid userId, CancellationToken ct)
    {
        var preview = await LoadAsync(offerId, ct);
        await using var _ = await locks.AcquireAsync($"request:{preview.RequestId}", TimeSpan.FromSeconds(30));

        db.ChangeTracker.Clear();
        var offer = await LoadAsync(offerId, ct);
        var now = clock.GetUtcNow();

        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.TripId == offer.TripId, ct)
                   ?? throw AppException.NotFound("Trip", offer.TripId);
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == offer.RequestId, ct)
                      ?? throw AppException.NotFound("Request", offer.RequestId);

        offer.Accept(userId, now);
        EnsureMatchable(trip, request, now);

        // Everything else still negotiating for this request is now moot.
        var others = await db.Offers.Where(o => o.RequestId == offer.RequestId && o.Id != offer.Id && o.Status == OfferStatus.Pending).ToListAsync(ct);
        foreach (var other in others)
        {
            other.Supersede();
            await bus.Publish(new OfferExpired(other.Id, other.TravelerId, other.RequesterId), ct);
            await NotifyCounterpartyAsync(other, other.ProposedBy, "offer.superseded", ct);
        }

        await bus.Publish(new OfferAccepted(offer.Id, offer.TripId, offer.RequestId, offer.TravelerId, offer.RequesterId,
            offer.Reward, request.ItemPrice, request.WeightKg, offer.Currency, now), ct);
        await NotifyCounterpartyAsync(offer, userId, "offer.accepted", ct);
        audit.Record("offer.accepted", "offer", offerId.ToString(), new { offer.Reward }, userId);
        analytics.Track("offer.accepted", userId, amount: offer.Reward, currency: offer.Currency);

        await db.SaveChangesAsync(ct);
        return ToDto(offer, trip, request, userId);
    }

    public async Task RejectAsync(Guid offerId, Guid userId, CancellationToken ct)
    {
        var offer = await LoadAsync(offerId, ct);
        offer.Reject(userId, clock.GetUtcNow());

        await bus.Publish(new OfferRejected(offer.Id, offer.TravelerId, offer.RequesterId, userId), ct);
        await NotifyCounterpartyAsync(offer, userId, "offer.rejected", ct);
        audit.Record("offer.rejected", "offer", offerId.ToString(), actorId: userId);
        await db.SaveChangesAsync(ct);
    }

    public async Task WithdrawAsync(Guid offerId, Guid userId, CancellationToken ct)
    {
        var offer = await LoadAsync(offerId, ct);
        if (!offer.IsParticipant(userId)) throw AppException.Forbidden("You are not part of this offer.");
        offer.Withdraw(userId);

        await bus.Publish(new OfferRejected(offer.Id, offer.TravelerId, offer.RequesterId, userId), ct);
        audit.Record("offer.withdrawn", "offer", offerId.ToString(), actorId: userId);
        await db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- queries

    public async Task<OfferDto> GetAsync(Guid offerId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var offer = await db.Offers.AsNoTracking().SingleOrDefaultAsync(o => o.Id == offerId, ct)
                    ?? throw AppException.NotFound("Offer", offerId);
        if (!isStaff && !offer.IsParticipant(userId)) throw AppException.NotFound("Offer", offerId);
        return await ToDtoAsync(offer, userId, ct);
    }

    public async Task<List<RevisionDto>> HistoryAsync(Guid offerId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var offer = await db.Offers.AsNoTracking().SingleOrDefaultAsync(o => o.Id == offerId, ct)
                    ?? throw AppException.NotFound("Offer", offerId);
        if (!isStaff && !offer.IsParticipant(userId)) throw AppException.NotFound("Offer", offerId);

        return await db.OfferRevisions.AsNoTracking().Where(r => r.OfferId == offerId).OrderBy(r => r.Number)
            .Select(r => new RevisionDto(r.Number, r.ProposedBy, r.Reward, r.Message, r.At)).ToListAsync(ct);
    }

    public async Task<PagedResult<OfferDto>> MineAsync(Guid userId, string? role, string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Offers.AsNoTracking().AsQueryable();
        query = role switch
        {
            "traveler" => query.Where(o => o.TravelerId == userId),
            "requester" => query.Where(o => o.RequesterId == userId),
            _ => query.Where(o => o.TravelerId == userId || o.RequesterId == userId)
        };
        if (Enum.TryParse<OfferStatus>(status, true, out var parsed)) query = query.Where(o => o.Status == parsed);

        var result = await query.OrderByDescending(o => o.UpdatedAt).ToPagedAsync(page, pageSize, ct);
        var tripIds = result.Items.Select(o => o.TripId).Distinct().ToList();
        var requestIds = result.Items.Select(o => o.RequestId).Distinct().ToList();
        var trips = await db.Trips.AsNoTracking().Where(t => tripIds.Contains(t.TripId)).ToDictionaryAsync(t => t.TripId, ct);
        var requests = await db.Requests.AsNoTracking().Where(r => requestIds.Contains(r.RequestId)).ToDictionaryAsync(r => r.RequestId, ct);

        return new PagedResult<OfferDto>(
            [.. result.Items.Select(o => ToDto(o, trips.GetValueOrDefault(o.TripId), requests.GetValueOrDefault(o.RequestId), userId))],
            result.Total, result.Page, result.PageSize);
    }

    // ---------------------------------------------------------------- helpers

    private async Task<Offer> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Offers.Include(o => o.Revisions).SingleOrDefaultAsync(o => o.Id == id, ct)
        ?? throw AppException.NotFound("Offer", id);

    private static void EnsureMatchable(TripSnapshot trip, RequestSnapshot request, DateTimeOffset now)
    {
        if (trip.Status != TripStatuses.Active || trip.DepartureAt <= now)
            throw AppException.Conflict("trip_unavailable", "This trip is no longer available.");
        if (request.Status != RequestStatuses.Open)
            throw AppException.Conflict("request_unavailable", "This request is no longer available.");
        if (!string.Equals(trip.OriginCountry, request.OriginCountry, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(trip.DestinationCountry, request.DestinationCountry, StringComparison.OrdinalIgnoreCase))
            throw AppException.Unprocessable("route_mismatch", "The trip and request are on different routes.");
        if (!string.Equals(trip.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
            throw AppException.Unprocessable("currency_mismatch", "The trip and request use different currencies.");
        if (trip.AvailableKg < request.WeightKg)
            throw AppException.Conflict("insufficient_capacity", "The trip does not have enough free capacity for this item.");
    }

    private async Task EnsureNotBlockedAsync(Guid travelerId, Guid requesterId, CancellationToken ct)
    {
        var trust = await db.UserTrust.AsNoTracking().Where(u => u.UserId == travelerId || u.UserId == requesterId).ToListAsync(ct);
        if (trust.Any(u => u.IsBlocked))
            throw AppException.Forbidden("One of the accounts involved is suspended.");

        var edge = await db.BlockEdges.AnyAsync(e =>
            (e.UserId == travelerId && e.OtherUserId == requesterId) || (e.UserId == requesterId && e.OtherUserId == travelerId), ct);
        if (edge) throw AppException.Forbidden("You cannot make offers to this user.");
    }

    private Task NotifyCounterpartyAsync(Offer offer, Guid actorId, string type, CancellationToken ct) =>
        bus.Publish(new NotificationRequested(offer.CounterpartyOf(actorId), type,
            new() { ["offerId"] = offer.Id.ToString(), ["reward"] = offer.Reward.ToString("0.##"), ["currency"] = offer.Currency }), ct);

    private async Task<OfferDto> ToDtoAsync(Offer offer, Guid viewerId, CancellationToken ct)
    {
        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.TripId == offer.TripId, ct);
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == offer.RequestId, ct);
        return ToDto(offer, trip, request, viewerId);
    }

    public static OfferDto ToDto(Offer o, TripSnapshot? trip, RequestSnapshot? request, Guid viewerId) => new(
        o.Id,
        trip is null ? null : new OfferTripInfo(trip.TripId, trip.OriginCountry, trip.OriginCity, trip.DestinationCountry, trip.DestinationCity, trip.DepartureAt, trip.PricePerKg),
        request is null ? null : new OfferRequestInfo(request.RequestId, request.Title, request.WeightKg, request.ItemPrice, request.OfferedReward),
        o.TravelerId, o.RequesterId, o.Reward, o.Currency, o.ProposedBy, o.Status.ToString(), o.Message,
        o.ExpiresAt, o.RevisionCount, o.IsAwaiting(viewerId), o.CreatedAt, o.UpdatedAt);
}
