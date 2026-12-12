using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Contracts.Trust;
using ShipForMe.Requests.Data;
using ShipForMe.Requests.Domain;
using ShipForMe.Requests.Services;

namespace ShipForMe.Requests.Consumers;

public sealed class UserRegisteredConsumer(RequestsDb db) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        var m = context.Message;
        if (await db.Requesters.AnyAsync(t => t.UserId == m.UserId, context.CancellationToken)) return;
        db.Requesters.Add(new RequesterInfo { UserId = m.UserId, DisplayName = RequesterInfo.ToDisplayName(m.FullName) });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserContactChangedConsumer(RequestsDb db) : IConsumer<UserContactChanged>
{
    public async Task Consume(ConsumeContext<UserContactChanged> context)
    {
        var r = await db.Requesters.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (r is null) return;
        r.DisplayName = RequesterInfo.ToDisplayName(context.Message.FullName);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class TrustScoreChangedConsumer(RequestsDb db) : IConsumer<TrustScoreChanged>
{
    public async Task Consume(ConsumeContext<TrustScoreChanged> context)
    {
        var m = context.Message;
        var r = await db.Requesters.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (r is null)
        {
            r = new RequesterInfo { UserId = m.UserId, DisplayName = "Member" };
            db.Requesters.Add(r);
        }
        r.KycVerified = m.KycVerified;
        r.TrustScore = m.TrustScore;
        r.AverageRating = m.AverageRating;
        r.RatingCount = m.RatingCount;
        r.CompletedOrders = m.CompletedOrders;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserBlockedConsumer(RequestsDb db) : IConsumer<UserBlocked>
{
    public async Task Consume(ConsumeContext<UserBlocked> context)
    {
        var r = await db.Requesters.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (r is null) return;
        r.IsBlocked = true;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserUnblockedConsumer(RequestsDb db) : IConsumer<UserUnblocked>
{
    public async Task Consume(ConsumeContext<UserUnblocked> context)
    {
        var r = await db.Requesters.SingleOrDefaultAsync(x => x.UserId == context.Message.UserId, context.CancellationToken);
        if (r is null) return;
        r.IsBlocked = false;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class FileScannedConsumer(RequestsDb db) : IConsumer<FileScanned>
{
    public async Task Consume(ConsumeContext<FileScanned> context)
    {
        var m = context.Message;
        var file = await db.KnownFiles.SingleOrDefaultAsync(f => f.FileId == m.FileId, context.CancellationToken);
        if (file is null)
            db.KnownFiles.Add(new KnownFile { FileId = m.FileId, OwnerId = m.OwnerId, Purpose = m.Purpose, Status = m.Status });
        else
            file.Status = m.Status;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

/// <summary>An order now exists for this request, so it is no longer open to other travelers.</summary>
public sealed class OrderCreatedConsumer(RequestsDb db, RequestService requests) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var r = await db.Requests.SingleOrDefaultAsync(x => x.Id == context.Message.RequestId, context.CancellationToken);
        if (r is null || r.Status != "Open") return;
        r.MarkMatched();
        await requests.PublishChangeAsync(r, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class OrderCancelledConsumer(RequestsDb db, RequestService requests, TimeProvider clock) : IConsumer<OrderCancelled>
{
    public async Task Consume(ConsumeContext<OrderCancelled> context)
    {
        var r = await db.Requests.SingleOrDefaultAsync(x => x.Id == context.Message.RequestId, context.CancellationToken);
        if (r is null || r.Status != "Matched") return;
        r.Reopen(clock.GetUtcNow());
        await requests.PublishChangeAsync(r, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

/// <summary>
/// Completed (confirmed delivery or dispute released to the traveler) closes the request.
/// Refunded (dispute decided for the requester) reopens it so they can find another traveler.
/// </summary>
public sealed class OrderStatusChangedConsumer(RequestsDb db, RequestService requests, TimeProvider clock) : IConsumer<OrderStatusChanged>
{
    public async Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var m = context.Message;
        if (m.Status is not (OrderStatuses.Completed or OrderStatuses.Refunded)) return;

        var r = await db.Requests.SingleOrDefaultAsync(x => x.Id == m.RequestId, context.CancellationToken);
        if (r is null || r.Status != "Matched") return;

        if (m.Status == OrderStatuses.Completed) r.Complete();
        else r.Reopen(clock.GetUtcNow());

        await requests.PublishChangeAsync(r, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
