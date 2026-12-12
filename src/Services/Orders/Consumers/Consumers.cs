using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Payments;
using ShipForMe.Contracts.Trust;
using ShipForMe.Orders.Data;
using ShipForMe.Orders.Domain;
using ShipForMe.Orders.Services;

namespace ShipForMe.Orders.Consumers;

/// <summary>An accepted offer becomes an order (idempotent per offer).</summary>
public sealed class OfferAcceptedConsumer(OrderService orders) : IConsumer<OfferAccepted>
{
    public Task Consume(ConsumeContext<OfferAccepted> context) =>
        orders.CreateFromOfferAsync(context.Message, context.CancellationToken);
}

public sealed class FundsHeldConsumer(OrdersDb db, OrderService orders, IPublishEndpoint bus, TimeProvider clock) : IConsumer<FundsHeld>
{
    public async Task Consume(ConsumeContext<FundsHeld> context)
    {
        var ct = context.CancellationToken;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, ct);
        if (order is null) return;

        // Payment landed after the order was cancelled (timeout race): the money must go back.
        if (order.Status is OrderStatuses.Cancelled)
        {
            await bus.Publish(new OrderCancelled(order.Id, order.TripId, order.RequestId, order.TravelerId, order.RequesterId,
                order.CancelReason ?? "paid_after_cancellation", true), ct);
            return;
        }

        var prev = order.Status;
        if (!order.MarkFunded(clock.GetUtcNow())) return;
        await orders.TransitionAsync(order, prev, null, ct);
    }
}

public sealed class FundsHoldFailedConsumer(OrdersDb db) : IConsumer<FundsHoldFailed>
{
    public async Task Consume(ConsumeContext<FundsHoldFailed> context)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, context.CancellationToken);
        if (order is null || order.Status != OrderStatuses.AwaitingPayment) return;
        await context.Publish(new NotificationRequested(order.RequesterId, "order.payment_failed",
            new() { ["orderId"] = order.Id.ToString(), ["reason"] = context.Message.Reason }), context.CancellationToken);
    }
}

public sealed class CapacityReservationFailedConsumer(OrdersDb db, OrderService orders) : IConsumer<CapacityReservationFailed>
{
    public async Task Consume(ConsumeContext<CapacityReservationFailed> context)
    {
        var ct = context.CancellationToken;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, ct);
        if (order is null || order.Status != OrderStatuses.AwaitingPayment) return;
        await orders.SystemCancelAsync(order, "capacity_unavailable", ct);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class DisputeOpenedConsumer(OrdersDb db, OrderService orders, TimeProvider clock) : IConsumer<DisputeOpened>
{
    public async Task Consume(ConsumeContext<DisputeOpened> context)
    {
        var ct = context.CancellationToken;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, ct);
        if (order is null || order.Status == OrderStatuses.Disputed) return;

        var prev = order.Status;
        order.EnterDispute(clock.GetUtcNow());
        await orders.TransitionAsync(order, prev, context.Message.OpenedBy, ct);
    }
}

/// <summary>
/// Closes the order after a dispute decision. Payments executes the money movement from the same event,
/// so Orders deliberately publishes no OrderCompleted/OrderCancelled here (that would double-pay).
/// </summary>
public sealed class DisputeResolvedConsumer(OrdersDb db, OrderService orders, TimeProvider clock) : IConsumer<DisputeResolved>
{
    public async Task Consume(ConsumeContext<DisputeResolved> context)
    {
        var ct = context.CancellationToken;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, ct);
        if (order is null || order.Status != OrderStatuses.Disputed) return;

        var prev = order.Status;
        order.ResolveDispute(context.Message.Resolution == DisputeResolutions.RefundRequester, clock.GetUtcNow());
        await orders.TransitionAsync(order, prev, null, ct);
    }
}

/// <summary>Fraud froze this order for manual review.</summary>
public sealed class HoldOrderConsumer(OrdersDb db, OrderService orders) : IConsumer<HoldOrderCommand>
{
    public async Task Consume(ConsumeContext<HoldOrderCommand> context)
    {
        var ct = context.CancellationToken;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == context.Message.OrderId, ct);
        if (order is null) return;
        await orders.HoldAsync(order, $"{context.Message.Source}: {context.Message.Reason}", ct);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>A blocked user cannot keep moving money through live orders: freeze them for review.</summary>
public sealed class UserBlockedConsumer(OrdersDb db, OrderService orders) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var ct = context.CancellationToken;
        var id = context.Message.UserId;
        string[] live = [OrderStatuses.Funded, OrderStatuses.ItemPurchased, OrderStatuses.InTransit, OrderStatuses.Delivered];
        var affected = await db.Orders.Where(o => (o.TravelerId == id || o.RequesterId == id) && live.Contains(o.Status)).ToListAsync(ct);
        foreach (var order in affected)
            await orders.HoldAsync(order, "participant_blocked", ct);
        await db.SaveChangesAsync(ct);
    }
}
