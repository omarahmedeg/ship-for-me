using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Orders;
using ShipForMe.Reviews.Data;
using ShipForMe.Reviews.Domain;

namespace ShipForMe.Reviews.Consumers;

public sealed class OrderCreatedConsumer(ReviewsDb db) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var m = context.Message;
        if (await db.Orders.AnyAsync(o => o.OrderId == m.OrderId, context.CancellationToken)) return;
        db.Orders.Add(new OrderInfo { OrderId = m.OrderId, TravelerId = m.TravelerId, RequesterId = m.RequesterId, Status = OrderStatuses.AwaitingPayment });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class OrderStatusChangedConsumer(ReviewsDb db) : IConsumer<OrderStatusChanged>
{
    public async Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var m = context.Message;
        var o = await db.Orders.SingleOrDefaultAsync(x => x.OrderId == m.OrderId, context.CancellationToken);
        if (o is null)
        {
            o = new OrderInfo { OrderId = m.OrderId, TravelerId = m.TravelerId, RequesterId = m.RequesterId };
            db.Orders.Add(o);
        }
        o.Status = m.Status;
        if (m.Status == OrderStatuses.Completed) o.CompletedAt ??= m.At;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserRegisteredConsumer(ReviewsDb db) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        await Names.UpsertAsync(db, context.Message.UserId, context.Message.FullName, context.CancellationToken);
    }
}

public sealed class UserContactChangedConsumer(ReviewsDb db) : IConsumer<UserContactChanged>
{
    public async Task Consume(ConsumeContext<UserContactChanged> context)
    {
        await Names.UpsertAsync(db, context.Message.UserId, context.Message.FullName, context.CancellationToken);
    }
}

internal static class Names
{
    public static async Task UpsertAsync(ReviewsDb db, Guid userId, string? fullName, CancellationToken ct)
    {
        var display = Display(fullName);
        var n = await db.Names.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (n is null) db.Names.Add(new UserName { UserId = userId, DisplayName = display });
        else n.DisplayName = display;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>"Omar Ahmed Hassan" becomes "Omar H." so reviews never reveal full names.</summary>
    internal static string Display(string? fullName)
    {
        var parts = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => "Member",
            1 => parts[0],
            _ => $"{parts[0]} {parts[^1][0]}."
        };
    }
}
