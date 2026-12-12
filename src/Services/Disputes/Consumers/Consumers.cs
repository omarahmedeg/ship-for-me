using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Orders;
using ShipForMe.Disputes.Data;
using ShipForMe.Disputes.Domain;

namespace ShipForMe.Disputes.Consumers;

public sealed class OrderCreatedConsumer(DisputesDb db) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var m = context.Message;
        if (await db.Orders.AnyAsync(o => o.OrderId == m.OrderId, context.CancellationToken)) return;
        db.Orders.Add(new OrderSnapshot
        {
            OrderId = m.OrderId,
            TravelerId = m.TravelerId,
            RequesterId = m.RequesterId,
            ItemPrice = m.ItemPrice,
            Reward = m.Reward,
            Currency = m.Currency,
            Status = OrderStatuses.AwaitingPayment
        });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class OrderStatusChangedConsumer(DisputesDb db) : IConsumer<OrderStatusChanged>
{
    public async Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var o = await db.Orders.SingleOrDefaultAsync(x => x.OrderId == context.Message.OrderId, context.CancellationToken);
        if (o is null) return;
        o.Status = context.Message.Status;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
