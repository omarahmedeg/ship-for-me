using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Matching.Contracts;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Domain;

namespace ShipForMe.Matching.Services;

/// <summary>Suggests the best requests for a trip, or the best trips for a request, using <see cref="MatchScorer"/>.</summary>
public sealed class MatchService(MatchingDb db, TimeProvider clock)
{
    private const int MaxCandidates = 300;
    private const int MaxResults = 20;

    public async Task<List<MatchDto>> RequestsForTripAsync(Guid tripId, Guid userId, CancellationToken ct)
    {
        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.TripId == tripId, ct) ?? throw AppException.NotFound("Trip", tripId);
        if (trip.TravelerId != userId) throw AppException.Forbidden("This trip belongs to another traveler.");
        if (trip.Status != "Active") return [];

        var travelerTrust = await TrustOfAsync(trip.TravelerId, ct);
        var blocked = await BlockedWithAsync(userId, ct);

        var candidates = await db.Requests.AsNoTracking()
            .Where(r => r.Status == "Open" && r.OriginCountry == trip.OriginCountry && r.DestinationCountry == trip.DestinationCountry
                        && r.Currency == trip.Currency && r.WeightKg <= trip.AvailableKg && r.RequesterId != userId)
            .OrderByDescending(r => r.UpdatedAt).Take(MaxCandidates).ToListAsync(ct);

        return candidates
            .Where(r => !blocked.Contains(r.RequesterId))
            .Select(r => (r, s: MatchScorer.Score(trip, r, travelerTrust)))
            .Where(x => x.s is not null)
            .OrderByDescending(x => x.s!.Total).Take(MaxResults)
            .Select(x => ToDto(trip, x.r, x.s!)).ToList();
    }

    public async Task<List<MatchDto>> TripsForRequestAsync(Guid requestId, Guid userId, CancellationToken ct)
    {
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == requestId, ct) ?? throw AppException.NotFound("Request", requestId);
        if (request.RequesterId != userId) throw AppException.Forbidden("This request belongs to another user.");
        if (request.Status != "Open") return [];

        var now = clock.GetUtcNow();
        var blocked = await BlockedWithAsync(userId, ct);

        var candidates = await db.Trips.AsNoTracking()
            .Where(t => t.Status == "Active" && t.DepartureAt > now && t.OriginCountry == request.OriginCountry
                        && t.DestinationCountry == request.DestinationCountry && t.Currency == request.Currency
                        && t.AvailableKg >= request.WeightKg && t.TravelerId != userId)
            .OrderBy(t => t.DepartureAt).Take(MaxCandidates).ToListAsync(ct);

        var travelerIds = candidates.Select(t => t.TravelerId).Distinct().ToList();
        var trust = await db.UserTrust.AsNoTracking().Where(u => travelerIds.Contains(u.UserId) && !u.IsBlocked)
            .ToDictionaryAsync(u => u.UserId, u => u.TrustScore, ct);

        return candidates
            .Where(t => trust.ContainsKey(t.TravelerId) && !blocked.Contains(t.TravelerId))
            .Select(t => (t, s: MatchScorer.Score(t, request, trust[t.TravelerId])))
            .Where(x => x.s is not null)
            .OrderByDescending(x => x.s!.Total).Take(MaxResults)
            .Select(x => ToDto(x.t, request, x.s!)).ToList();
    }

    private async Task<int> TrustOfAsync(Guid userId, CancellationToken ct) =>
        await db.UserTrust.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.TrustScore).FirstOrDefaultAsync(ct);

    private async Task<HashSet<Guid>> BlockedWithAsync(Guid userId, CancellationToken ct)
    {
        var edges = await db.BlockEdges.AsNoTracking().Where(e => e.UserId == userId || e.OtherUserId == userId).ToListAsync(ct);
        return edges.Select(e => e.UserId == userId ? e.OtherUserId : e.UserId).ToHashSet();
    }

    private static MatchDto ToDto(TripSnapshot t, RequestSnapshot r, MatchScore s) =>
        new(t.TripId, r.RequestId, s.Total, s.Route, s.Capacity, s.Date, s.Price, s.Trust, MatchScorer.SuggestedReward(t, r));
}
