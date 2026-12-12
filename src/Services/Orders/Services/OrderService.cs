using System.Security.Cryptography;
using System.Text;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Streams;
using ShipForMe.Orders.Contracts;
using ShipForMe.Orders.Data;
using ShipForMe.Orders.Domain;

namespace ShipForMe.Orders.Services;

public sealed class OrderService(
    OrdersDb db, IPublishEndpoint bus, IRateLimiter limiter, IDataProtectionProvider dataProtection,
    IAuditLog audit, IFraudSignals fraud, IAnalytics analytics, TimeProvider clock)
{
    private readonly IDataProtector _protector = dataProtection.CreateProtector("orders.handover.v1");

    // ---------------------------------------------------------------- creation (from OfferAccepted)

    /// <summary>Idempotent: one order per accepted offer (unique index on OfferId).</summary>
    public async Task<Order?> CreateFromOfferAsync(OfferAccepted m, CancellationToken ct)
    {
        if (await db.Orders.AnyAsync(o => o.OfferId == m.OfferId, ct)) return null;

        var now = clock.GetUtcNow();
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var order = Order.Create(m.OfferId, m.TripId, m.RequestId, m.TravelerId, m.RequesterId,
            m.ItemPrice, m.Reward, m.WeightKg, m.Currency, _protector.Protect(code), now);
        db.Orders.Add(order);

        await bus.Publish(new OrderCreated(order.Id, order.OfferId, order.TripId, order.RequestId, order.TravelerId,
            order.RequesterId, order.ItemPrice, order.Reward, order.WeightKg, order.Currency, order.PaymentDeadline), ct);
        await bus.Publish(StatusChanged(order, "None", now), ct);

        foreach (var uid in new[] { order.RequesterId, order.TravelerId })
            await bus.Publish(new NotificationRequested(uid, "order.created", Data(order)), ct);

        fraud.Emit(FraudSignalTypes.OrderCreated, order.RequesterId, order.ItemPrice + order.Reward,
            new() { ["orderId"] = order.Id.ToString(), ["travelerId"] = order.TravelerId.ToString() });
        audit.Record("order.created", "order", order.Id.ToString(), new { order.OfferId, order.ItemPrice, order.Reward });
        analytics.Track("order.created", order.RequesterId, order.Id, order.ItemPrice + order.Reward, order.Currency);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return null; // another delivery of the same message won the race
        }
        return order;
    }

    // ---------------------------------------------------------------- queries

    public async Task<PagedResult<OrderDto>> MineAsync(Guid userId, string? role, string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking().AsQueryable();
        query = role?.ToLowerInvariant() switch
        {
            "traveler" => query.Where(o => o.TravelerId == userId),
            "requester" => query.Where(o => o.RequesterId == userId),
            _ => query.Where(o => o.TravelerId == userId || o.RequesterId == userId)
        };
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(o => o.Status == status);

        return await query.OrderByDescending(o => o.UpdatedAt).ToPagedAsync(o => ToDto(o, userId), page, pageSize, ct);
    }

    public async Task<OrderDetailDto> GetAsync(Guid id, Guid userId, bool isStaff, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Timeline).SingleOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw AppException.NotFound("Order", id);
        if (!isStaff && !order.IsParticipant(userId)) throw AppException.NotFound("Order", id);

        var timeline = order.Timeline.OrderBy(t => t.At).Select(t => new TimelineEntryDto(t.Type, t.ActorId, t.Note, t.At)).ToList();
        return new OrderDetailDto(ToDto(order, userId), timeline);
    }

    /// <summary>The requester reads the code to hand it to the traveler in person. Travelers never receive it.</summary>
    public async Task<HandoverCodeDto> GetHandoverCodeAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw AppException.NotFound("Order", id);
        if (order.RequesterId != userId) throw AppException.NotFound("Order", id);
        if (!(order.IsActive || order.Status == OrderStatuses.OnHold))
            throw AppException.Conflict("code_unavailable", "The handover code is not available for this order.");
        return new HandoverCodeDto(_protector.Unprotect(order.HandoverCodeProtected));
    }

    // ---------------------------------------------------------------- traveler actions

    public async Task<OrderDto> MarkPurchasedAsync(Guid id, Guid userId, MarkPurchasedRequest req, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        var prev = order.Status;
        order.MarkPurchased(userId, req.ReceiptFileId, req.Note, clock.GetUtcNow());
        await TransitionAsync(order, prev, userId, ct);
        return ToDto(order, userId);
    }

    public async Task<OrderDto> MarkInTransitAsync(Guid id, Guid userId, MarkInTransitRequest req, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        var prev = order.Status;
        order.MarkInTransit(userId, req.Note, clock.GetUtcNow());
        await TransitionAsync(order, prev, userId, ct);
        return ToDto(order, userId);
    }

    /// <summary>
    /// The traveler enters the code the requester reads out at hand-over. Attempts are rate limited and every
    /// failure is a fraud signal, so the 6-digit space cannot be brute-forced.
    /// </summary>
    public async Task<OrderDto> VerifyHandoverAsync(Guid id, Guid userId, string code, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order.TravelerId != userId) throw AppException.Forbidden("Only the traveler can confirm the handover.");
        if (order.Status != OrderStatuses.InTransit)
            throw AppException.Conflict("invalid_state", $"You cannot confirm delivery while the order is {order.Status}.");

        var attempt = await limiter.TryAcquireAsync($"handover:{id}", 5, TimeSpan.FromMinutes(30));
        if (!attempt.Allowed)
        {
            fraud.Emit(FraudSignalTypes.HandoverCodeFailed, userId, null,
                new() { ["orderId"] = id.ToString(), ["reason"] = "locked_out" });
            await db.SaveChangesAsync(ct);
            throw AppException.TooManyRequests($"Too many wrong codes. Try again in {Math.Ceiling(attempt.RetryAfter.TotalMinutes)} minutes.");
        }

        var expected = Encoding.UTF8.GetBytes(_protector.Unprotect(order.HandoverCodeProtected));
        var given = Encoding.UTF8.GetBytes(code.Trim());
        if (!CryptographicOperations.FixedTimeEquals(expected, given))
        {
            fraud.Emit(FraudSignalTypes.HandoverCodeFailed, userId, null, new() { ["orderId"] = id.ToString(), ["reason"] = "wrong_code" });
            await db.SaveChangesAsync(ct);
            throw AppException.BadRequest("invalid_code", "That code is not correct.");
        }

        await limiter.ResetAsync($"handover:{id}");
        var prev = order.Status;
        order.MarkDelivered(userId, clock.GetUtcNow());
        await TransitionAsync(order, prev, userId, ct);
        return ToDto(order, userId);
    }

    // ---------------------------------------------------------------- requester actions

    public async Task<OrderDto> ConfirmAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        var prev = order.Status;
        var now = clock.GetUtcNow();
        order.Confirm(userId, now);
        await TransitionAsync(order, prev, userId, ct, save: false);
        await bus.Publish(new OrderCompleted(order.Id, order.TripId, order.RequestId, order.TravelerId, order.RequesterId, now), ct);
        analytics.Track("order.completed", order.RequesterId, order.Id, order.Reward, order.Currency);
        await db.SaveChangesAsync(ct);
        return ToDto(order, userId);
    }

    // ---------------------------------------------------------------- cancellation (traveler, requester or staff)

    public async Task<OrderDto> CancelAsync(Guid id, Guid? userId, bool isStaff, string reason, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        var prev = order.Status;
        var refund = order.Cancel(userId, isStaff, reason, clock.GetUtcNow());
        await PublishCancelledAsync(order, prev, userId, reason, refund, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(order, userId ?? Guid.Empty);
    }

    /// <summary>Used by timers and consumers; the caller is responsible for saving.</summary>
    public async Task SystemCancelAsync(Order order, string reason, CancellationToken ct)
    {
        var prev = order.Status;
        var refund = order.Cancel(null, true, reason, clock.GetUtcNow());
        await PublishCancelledAsync(order, prev, null, reason, refund, ct);
    }

    private async Task PublishCancelledAsync(Order order, string prev, Guid? actorId, string reason, bool refund, CancellationToken ct)
    {
        await bus.Publish(StatusChanged(order, prev, clock.GetUtcNow()), ct);
        await bus.Publish(new OrderCancelled(order.Id, order.TripId, order.RequestId, order.TravelerId, order.RequesterId, reason, refund), ct);

        foreach (var uid in Audience(order, actorId))
            await bus.Publish(new NotificationRequested(uid, "order.cancelled", Data(order, ("reason", reason))), ct);

        audit.Record("order.cancelled", "order", order.Id.ToString(), new { reason, refund, prev }, actorId);
        analytics.Track("order.cancelled", actorId, order.Id, dimensions: new() { ["reason"] = reason });
    }

    // ---------------------------------------------------------------- disputes, holds, completion by timer

    public async Task AutoCompleteAsync(Order order, CancellationToken ct)
    {
        var prev = order.Status;
        var now = clock.GetUtcNow();
        order.AutoComplete(now);
        if (order.Status != OrderStatuses.Completed) return;

        await TransitionAsync(order, prev, null, ct, save: false);
        await bus.Publish(new OrderCompleted(order.Id, order.TripId, order.RequestId, order.TravelerId, order.RequesterId, now), ct);
        analytics.Track("order.completed", order.RequesterId, order.Id, order.Reward, order.Currency);
    }

    public async Task HoldAsync(Order order, string reason, CancellationToken ct)
    {
        var prev = order.Status;
        order.Hold(reason, clock.GetUtcNow());
        if (order.Status != OrderStatuses.OnHold) return;
        await TransitionAsync(order, prev, null, ct, save: false);
    }

    public async Task<OrderDto> ReleaseHoldAsync(Guid id, Guid adminId, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        var prev = order.Status;
        order.ReleaseHold(adminId, clock.GetUtcNow());
        await TransitionAsync(order, prev, adminId, ct);
        audit.Record("order.hold_released", "order", id.ToString(), actorId: adminId);
        await db.SaveChangesAsync(ct);
        return ToDto(order, adminId);
    }

    public async Task<OrderDto> AdminHoldAsync(Guid id, Guid adminId, string reason, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order.Status == OrderStatuses.OnHold) return ToDto(order, adminId);
        await HoldAsync(order, reason, ct);
        audit.Record("order.held", "order", id.ToString(), new { reason }, adminId);
        await db.SaveChangesAsync(ct);
        return ToDto(order, adminId);
    }

    // ---------------------------------------------------------------- shared helpers

    internal async Task TransitionAsync(Order order, string previous, Guid? actorId, CancellationToken ct, bool save = true)
    {
        var now = clock.GetUtcNow();
        await bus.Publish(StatusChanged(order, previous, now), ct);

        var type = $"order.{order.Timeline[^1].Type}";
        foreach (var uid in Audience(order, actorId))
            await bus.Publish(new NotificationRequested(uid, type, Data(order)), ct);

        audit.Record(type, "order", order.Id.ToString(), new { from = previous, to = order.Status }, actorId);
        if (save) await db.SaveChangesAsync(ct);
    }

    private async Task<Order> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct) ?? throw AppException.NotFound("Order", id);

    private static IEnumerable<Guid> Audience(Order order, Guid? actorId) =>
        new[] { order.TravelerId, order.RequesterId }.Where(u => u != actorId);

    private static Dictionary<string, string> Data(Order o, params (string Key, string Value)[] extra)
    {
        var d = new Dictionary<string, string>
        {
            ["orderId"] = o.Id.ToString(),
            ["status"] = o.Status,
            ["amount"] = (o.ItemPrice + o.Reward).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            ["currency"] = o.Currency
        };
        foreach (var (k, v) in extra) d[k] = v;
        return d;
    }

    internal static OrderStatusChanged StatusChanged(Order o, string previous, DateTimeOffset at) =>
        new(o.Id, o.TripId, o.RequestId, o.TravelerId, o.RequesterId, o.Status, previous, at);

    public static OrderDto ToDto(Order o, Guid viewer) => new(
        o.Id, o.OfferId, o.TripId, o.RequestId, o.TravelerId, o.RequesterId, o.ItemPrice, o.Reward, o.WeightKg,
        o.Currency, o.Status, o.PaymentDeadline, o.AutoConfirmAt, o.FundedAt, o.DeliveredAt, o.CompletedAt,
        o.CancelReason, o.PurchaseReceiptFileId,
        viewer == o.TravelerId ? "traveler" : viewer == o.RequesterId ? "requester" : "staff",
        o.CreatedAt, o.UpdatedAt);
}
