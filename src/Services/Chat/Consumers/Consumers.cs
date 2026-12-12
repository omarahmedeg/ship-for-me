using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Chat.Data;
using ShipForMe.Chat.Domain;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;

namespace ShipForMe.Chat.Consumers;

/// <summary>Negotiating an offer opens (or reopens) the conversation between the two people.</summary>
public sealed class OfferCreatedConsumer(ChatDb db) : IConsumer<OfferCreated>
{
    public async Task Consume(ConsumeContext<OfferCreated> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var conv = await db.Conversations.SingleOrDefaultAsync(c => c.TripId == m.TripId && c.RequestId == m.RequestId, ct);
        if (conv is null)
        {
            db.Conversations.Add(new Conversation
            {
                TravelerId = m.TravelerId,
                RequesterId = m.RequesterId,
                TripId = m.TripId,
                RequestId = m.RequestId,
                OfferId = m.OfferId
            });
        }
        else if (conv.OrderId is null)
        {
            conv.OfferId = m.OfferId;
            conv.Closed = false;
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { /* parallel delivery */ }
    }
}

public sealed class OfferRejectedConsumer(ChatDb db) : IConsumer<OfferRejected>
{
    public Task Consume(ConsumeContext<OfferRejected> context) =>
        OfferClosed.CloseAsync(db, context.Message.OfferId, context.CancellationToken);
}

public sealed class OfferExpiredConsumer(ChatDb db) : IConsumer<OfferExpired>
{
    public Task Consume(ConsumeContext<OfferExpired> context) =>
        OfferClosed.CloseAsync(db, context.Message.OfferId, context.CancellationToken);
}

internal static class OfferClosed
{
    /// <summary>A negotiation that ended without an order leaves a read-only history.</summary>
    public static async Task CloseAsync(ChatDb db, Guid offerId, CancellationToken ct)
    {
        var conv = await db.Conversations.SingleOrDefaultAsync(c => c.OfferId == offerId && c.OrderId == null, ct);
        if (conv is null) return;
        conv.Closed = true;
        await db.SaveChangesAsync(ct);
    }
}

public sealed class OrderCreatedConsumer(ChatDb db) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var conv = await db.Conversations.SingleOrDefaultAsync(c => c.OfferId == m.OfferId || (c.TripId == m.TripId && c.RequestId == m.RequestId), ct);
        if (conv is null)
        {
            conv = new Conversation { TravelerId = m.TravelerId, RequesterId = m.RequesterId, TripId = m.TripId, RequestId = m.RequestId, OfferId = m.OfferId };
            db.Conversations.Add(conv);
        }
        conv.OrderId = m.OrderId;
        conv.Closed = false;
        conv.ReadOnlyAfter = null;
        await db.SaveChangesAsync(ct);
    }
}

public sealed class OrderStatusChangedConsumer(ChatDb db, TimeProvider clock) : IConsumer<OrderStatusChanged>
{
    public async Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var conv = await db.Conversations.SingleOrDefaultAsync(c => c.OrderId == m.OrderId, ct);
        if (conv is null) return;

        switch (m.Status)
        {
            case OrderStatuses.Funded:
            case OrderStatuses.ItemPurchased:
            case OrderStatuses.InTransit:
            case OrderStatuses.Delivered:
                conv.PaymentSecured = true;
                break;
            case OrderStatuses.Completed:
            case OrderStatuses.Cancelled:
            case OrderStatuses.Refunded:
                // Keep talking for a while (reviews, loose ends), then the conversation becomes read-only.
                conv.ReadOnlyAfter = clock.GetUtcNow().AddDays(14);
                break;
        }
        await db.SaveChangesAsync(ct);
    }
}

public sealed class UserRegisteredConsumer(ChatDb db) : IConsumer<UserRegistered>
{
    public Task Consume(ConsumeContext<UserRegistered> context) =>
        ChatNames.UpsertAsync(db, context.Message.UserId, context.Message.FullName, context.CancellationToken);
}

public sealed class UserContactChangedConsumer(ChatDb db) : IConsumer<UserContactChanged>
{
    public Task Consume(ConsumeContext<UserContactChanged> context) =>
        ChatNames.UpsertAsync(db, context.Message.UserId, context.Message.FullName, context.CancellationToken);
}

internal static class ChatNames
{
    public static async Task UpsertAsync(ChatDb db, Guid userId, string? fullName, CancellationToken ct)
    {
        var parts = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var display = parts.Length switch { 0 => "Member", 1 => parts[0], _ => $"{parts[0]} {parts[^1][0]}." };
        var n = await db.Names.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (n is null) db.Names.Add(new UserName { UserId = userId, DisplayName = display });
        else n.DisplayName = display;
        await db.SaveChangesAsync(ct);
    }
}

public sealed class UserBlockedConsumer(ChatDb db) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var id = context.Message.UserId;
        if (await db.BlockedUsers.AnyAsync(b => b.UserId == id, context.CancellationToken)) return;
        db.BlockedUsers.Add(new BlockedUser { UserId = id });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserUnblockedConsumer(ChatDb db) : IConsumer<UserUnblocked>
{
    public async Task Consume(ConsumeContext<UserUnblocked> context) =>
        await db.BlockedUsers.Where(b => b.UserId == context.Message.UserId).ExecuteDeleteAsync(context.CancellationToken);
}

public sealed class UserBlockListChangedConsumer(ChatDb db) : IConsumer<UserBlockListChanged>
{
    public async Task Consume(ConsumeContext<UserBlockListChanged> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        var edge = await db.BlockEdges.SingleOrDefaultAsync(e => e.UserId == m.UserId && e.OtherUserId == m.OtherUserId, ct);
        if (m.Blocked && edge is null) db.BlockEdges.Add(new BlockEdge { UserId = m.UserId, OtherUserId = m.OtherUserId });
        if (!m.Blocked && edge is not null) db.BlockEdges.Remove(edge);
        await db.SaveChangesAsync(ct);
    }
}
