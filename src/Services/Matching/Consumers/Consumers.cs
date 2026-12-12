using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Domain;

namespace ShipForMe.Matching.Consumers;

public sealed class TripUpsertedConsumer(MatchingDb db) : IConsumer<TripUpserted>
{
    public async Task Consume(ConsumeContext<TripUpserted> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var snap = await db.Trips.SingleOrDefaultAsync(t => t.TripId == m.TripId, ct);
        if (snap is not null && snap.UpdatedAt > m.UpdatedAt) return; // stale, out-of-order delivery

        if (snap is null)
        {
            snap = new TripSnapshot { TripId = m.TripId };
            db.Trips.Add(snap);
        }
        snap.TravelerId = m.TravelerId;
        snap.OriginCountry = m.OriginCountry;
        snap.OriginCity = m.OriginCity;
        snap.DestinationCountry = m.DestinationCountry;
        snap.DestinationCity = m.DestinationCity;
        snap.DepartureAt = m.DepartureAt;
        snap.AvailableKg = m.AvailableKg;
        snap.PricePerKg = m.PricePerKg;
        snap.Currency = m.Currency;
        snap.Status = m.Status;
        snap.UpdatedAt = m.UpdatedAt;

        // A trip that can no longer carry anything invalidates the negotiations built on it.
        if (m.Status is TripStatuses.Cancelled or TripStatuses.Expired or TripStatuses.Completed)
        {
            var pending = await db.Offers.Where(o => o.TripId == m.TripId && o.Status == OfferStatus.Pending).ToListAsync(ct);
            foreach (var offer in pending)
            {
                offer.Expire();
                await context.Publish(new OfferExpired(offer.Id, offer.TravelerId, offer.RequesterId), ct);
                await context.Publish(new NotificationRequested(offer.RequesterId, "offer.trip_closed",
                    new() { ["offerId"] = offer.Id.ToString() }), ct);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}

public sealed class RequestUpsertedConsumer(MatchingDb db) : IConsumer<RequestUpserted>
{
    public async Task Consume(ConsumeContext<RequestUpserted> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var snap = await db.Requests.SingleOrDefaultAsync(r => r.RequestId == m.RequestId, ct);
        if (snap is not null && snap.UpdatedAt > m.UpdatedAt) return;

        if (snap is null)
        {
            snap = new RequestSnapshot { RequestId = m.RequestId };
            db.Requests.Add(snap);
        }
        snap.RequesterId = m.RequesterId;
        snap.Title = m.Title;
        snap.OriginCountry = m.OriginCountry;
        snap.OriginCity = m.OriginCity;
        snap.DestinationCountry = m.DestinationCountry;
        snap.DestinationCity = m.DestinationCity;
        snap.WeightKg = m.WeightKg;
        snap.ItemPrice = m.ItemPrice;
        snap.OfferedReward = m.OfferedReward;
        snap.Currency = m.Currency;
        snap.NeededBy = m.NeededBy;
        snap.Status = m.Status;
        snap.UpdatedAt = m.UpdatedAt;

        if (m.Status is RequestStatuses.Cancelled or RequestStatuses.Expired)
        {
            var pending = await db.Offers.Where(o => o.RequestId == m.RequestId && o.Status == OfferStatus.Pending).ToListAsync(ct);
            foreach (var offer in pending)
            {
                offer.Expire();
                await context.Publish(new OfferExpired(offer.Id, offer.TravelerId, offer.RequesterId), ct);
                await context.Publish(new NotificationRequested(offer.TravelerId, "offer.request_closed",
                    new() { ["offerId"] = offer.Id.ToString() }), ct);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}

public sealed class TrustScoreChangedConsumer(MatchingDb db) : IConsumer<TrustScoreChanged>
{
    public async Task Consume(ConsumeContext<TrustScoreChanged> context)
    {
        var m = context.Message;
        var u = await db.UserTrust.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (u is null)
        {
            u = new UserTrust { UserId = m.UserId };
            db.UserTrust.Add(u);
        }
        u.TrustScore = m.TrustScore;
        u.KycVerified = m.KycVerified;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserRegisteredConsumer(MatchingDb db) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        if (await db.UserTrust.AnyAsync(u => u.UserId == context.Message.UserId, context.CancellationToken)) return;
        db.UserTrust.Add(new UserTrust { UserId = context.Message.UserId, TrustScore = 20 });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserBlockedConsumer(MatchingDb db) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var ct = context.CancellationToken;
        var id = context.Message.UserId;
        var u = await db.UserTrust.SingleOrDefaultAsync(x => x.UserId == id, ct);
        if (u is null) { u = new UserTrust { UserId = id }; db.UserTrust.Add(u); }
        u.IsBlocked = true;

        var pending = await db.Offers.Where(o => (o.TravelerId == id || o.RequesterId == id) && o.Status == OfferStatus.Pending).ToListAsync(ct);
        foreach (var offer in pending)
        {
            offer.Expire();
            await context.Publish(new OfferExpired(offer.Id, offer.TravelerId, offer.RequesterId), ct);
        }
        await db.SaveChangesAsync(ct);
    }
}

public sealed class UserUnblockedConsumer(MatchingDb db) : IConsumer<UserUnblocked>
{
    public async Task Consume(ConsumeContext<UserUnblocked> context)
    {
        var u = await db.UserTrust.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (u is null) return;
        u.IsBlocked = false;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserBlockListChangedConsumer(MatchingDb db) : IConsumer<UserBlockListChanged>
{
    public async Task Consume(ConsumeContext<UserBlockListChanged> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var edge = await db.BlockEdges.SingleOrDefaultAsync(e => e.UserId == m.UserId && e.OtherUserId == m.OtherUserId, ct);
        if (m.Blocked && edge is null) db.BlockEdges.Add(new UserBlockEdge { UserId = m.UserId, OtherUserId = m.OtherUserId });
        if (!m.Blocked && edge is not null) db.BlockEdges.Remove(edge);

        if (m.Blocked)
        {
            var pending = await db.Offers.Where(o => o.Status == OfferStatus.Pending &&
                ((o.TravelerId == m.UserId && o.RequesterId == m.OtherUserId) || (o.TravelerId == m.OtherUserId && o.RequesterId == m.UserId))).ToListAsync(ct);
            foreach (var offer in pending)
            {
                offer.Expire();
                await context.Publish(new OfferExpired(offer.Id, offer.TravelerId, offer.RequesterId), ct);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
