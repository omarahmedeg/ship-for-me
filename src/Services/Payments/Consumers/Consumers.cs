using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Contracts.Trust;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;
using ShipForMe.Payments.Services;

namespace ShipForMe.Payments.Consumers;

public sealed class OrderCreatedConsumer(PaymentService payments) : IConsumer<OrderCreated>
{
    public Task Consume(ConsumeContext<OrderCreated> context) =>
        payments.CreateForOrderAsync(context.Message, context.CancellationToken);
}

/// <summary>Delivery confirmed: release escrow to the traveler's wallet.</summary>
public sealed class OrderCompletedConsumer(PaymentsDb db, PaymentService payments) : IConsumer<OrderCompleted>
{
    public async Task Consume(ConsumeContext<OrderCompleted> context)
    {
        await payments.ReleaseAsync(context.Message.OrderId, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

/// <summary>Cancelled: refund funds held in escrow, or cancel the unpaid payment intent.</summary>
public sealed class OrderCancelledConsumer(PaymentsDb db, PaymentService payments) : IConsumer<OrderCancelled>
{
    public async Task Consume(ConsumeContext<OrderCancelled> context)
    {
        await payments.RefundOrCancelAsync(context.Message.OrderId, context.Message.Reason, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class DisputeResolvedConsumer(PaymentsDb db, PaymentService payments) : IConsumer<DisputeResolved>
{
    public async Task Consume(ConsumeContext<DisputeResolved> context)
    {
        await payments.SettleDisputeAsync(context.Message, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class TrustScoreChangedConsumer(PaymentsDb db) : IConsumer<TrustScoreChanged>
{
    public async Task Consume(ConsumeContext<TrustScoreChanged> context)
    {
        var m = context.Message;
        var u = await db.UserRisks.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (u is null) { u = new UserRisk { UserId = m.UserId }; db.UserRisks.Add(u); }
        u.KycVerified = m.KycVerified;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserBlockedConsumer(PaymentsDb db) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var u = await db.UserRisks.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (u is null) { u = new UserRisk { UserId = context.Message.UserId }; db.UserRisks.Add(u); }
        u.IsBlocked = true;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserUnblockedConsumer(PaymentsDb db) : IConsumer<UserUnblocked>
{
    public async Task Consume(ConsumeContext<UserUnblocked> context)
    {
        var u = await db.UserRisks.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (u is null) return;
        u.IsBlocked = false;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
