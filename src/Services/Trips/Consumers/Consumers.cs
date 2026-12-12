using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Trips.Data;
using ShipForMe.Trips.Domain;
using ShipForMe.Trips.Services;

namespace ShipForMe.Trips.Consumers;

public sealed class UserRegisteredConsumer(TripsDb db) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        var m = context.Message;
        if (await db.Travelers.AnyAsync(t => t.UserId == m.UserId, context.CancellationToken)) return;
        db.Travelers.Add(new TravelerInfo { UserId = m.UserId, DisplayName = TravelerInfo.ToDisplayName(m.FullName) });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserContactChangedConsumer(TripsDb db) : IConsumer<UserContactChanged>
{
    public async Task Consume(ConsumeContext<UserContactChanged> context)
    {
        var t = await db.Travelers.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (t is null) return;
        t.DisplayName = TravelerInfo.ToDisplayName(context.Message.FullName);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class TrustScoreChangedConsumer(TripsDb db) : IConsumer<TrustScoreChanged>
{
    public async Task Consume(ConsumeContext<TrustScoreChanged> context)
    {
        var m = context.Message;
        var t = await db.Travelers.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (t is null)
        {
            t = new TravelerInfo { UserId = m.UserId, DisplayName = "Member" };
            db.Travelers.Add(t);
        }
        t.KycVerified = m.KycVerified;
        t.TrustScore = m.TrustScore;
        t.AverageRating = m.AverageRating;
        t.RatingCount = m.RatingCount;
        t.CompletedOrders = m.CompletedOrders;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserBlockedConsumer(TripsDb db) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var t = await db.Travelers.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (t is null) return;
        t.IsBlocked = true;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserUnblockedConsumer(TripsDb db) : IConsumer<UserUnblocked>
{
    public async Task Consume(ConsumeContext<UserUnblocked> context)
    {
        var t = await db.Travelers.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (t is null) return;
        t.IsBlocked = false;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

/// <summary>
/// An order was created for a trip: reserve the kilos. Idempotent per order. The trip row carries an xmin
/// concurrency token, so concurrent orders cannot over-reserve (the loser retries and then fails cleanly).
/// </summary>
public sealed class OrderCreatedConsumer(TripsDb db, TripService trips, TimeProvider clock) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        if (await db.Reservations.AnyAsync(r => r.OrderId == m.OrderId, ct)) return;

        var trip = await db.Trips.SingleOrDefaultAsync(t => t.Id == m.TripId, ct);
        string? failure = null;
        if (trip is null || !trip.TryReserve(m.WeightKg, clock.GetUtcNow(), out failure))
        {
            await context.Publish(new CapacityReservationFailed(m.OrderId, failure ?? "Trip not found."), ct);
            await db.SaveChangesAsync(ct);
            return;
        }

        db.Reservations.Add(new CapacityReservation { OrderId = m.OrderId, TripId = m.TripId, Kg = m.WeightKg });
        await trips.PublishChangeAsync(trip, ct);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class OrderCancelledConsumer(TripsDb db, TripService trips) : IConsumer<OrderCancelled>
{
    public async Task Consume(ConsumeContext<OrderCancelled> context)
    {
        var ct = context.CancellationToken;
        var reservation = await db.Reservations.SingleOrDefaultAsync(r => r.OrderId == context.Message.OrderId, ct);
        if (reservation is null || reservation.Released) return;

        reservation.Released = true;
        var trip = await db.Trips.SingleOrDefaultAsync(t => t.Id == reservation.TripId, ct);
        if (trip is not null)
        {
            trip.Release(reservation.Kg);
            await trips.PublishChangeAsync(trip, ct);
        }
        await db.SaveChangesAsync(ct);
    }
}
