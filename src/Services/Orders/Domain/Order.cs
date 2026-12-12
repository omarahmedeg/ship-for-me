using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Contracts.Orders;
using S = ShipForMe.Contracts.Orders.OrderStatuses;

namespace ShipForMe.Orders.Domain;

/// <summary>
/// The order aggregate. Every transition is guarded here, so the lifecycle rules live in one testable place:
/// AwaitingPayment, Funded, ItemPurchased, InTransit, Delivered, Completed, plus Cancelled, Disputed, Refunded, OnHold.
/// </summary>
public class Order : Entity
{
    public static readonly TimeSpan PaymentWindow = TimeSpan.FromHours(24);
    public static readonly TimeSpan AutoConfirmWindow = TimeSpan.FromHours(72);

    public Guid OfferId { get; private set; }
    public Guid TripId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid TravelerId { get; private set; }
    public Guid RequesterId { get; private set; }
    public decimal ItemPrice { get; private set; }
    public decimal Reward { get; private set; }
    public decimal WeightKg { get; private set; }
    public string Currency { get; private set; } = "USD";

    public string Status { get; private set; } = S.AwaitingPayment;
    public string? StatusBeforeInterruption { get; private set; }

    /// <summary>Encrypted 6-digit code the requester shows the traveler at hand-over.</summary>
    public string HandoverCodeProtected { get; private set; } = "";

    public DateTimeOffset PaymentDeadline { get; private set; }
    public DateTimeOffset? FundedAt { get; private set; }
    public DateTimeOffset? PurchasedAt { get; private set; }
    public DateTimeOffset? ShippedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? AutoConfirmAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancelReason { get; private set; }
    public Guid? PurchaseReceiptFileId { get; private set; }

    public uint Version { get; private set; }

    public List<OrderEvent> Timeline { get; private set; } = [];

    private Order() { }

    public static Order Create(
        Guid offerId, Guid tripId, Guid requestId, Guid travelerId, Guid requesterId,
        decimal itemPrice, decimal reward, decimal weightKg, string currency, string protectedCode, DateTimeOffset now)
    {
        var order = new Order
        {
            OfferId = offerId,
            TripId = tripId,
            RequestId = requestId,
            TravelerId = travelerId,
            RequesterId = requesterId,
            ItemPrice = itemPrice,
            Reward = reward,
            WeightKg = weightKg,
            Currency = currency,
            HandoverCodeProtected = protectedCode,
            PaymentDeadline = now + PaymentWindow
        };
        order.Log("created", null, null, now);
        return order;
    }

    public bool IsParticipant(Guid userId) => userId == TravelerId || userId == RequesterId;
    public Guid CounterpartyOf(Guid userId) => userId == TravelerId ? RequesterId : TravelerId;
    public bool IsTerminal => Status is S.Completed or S.Cancelled or S.Refunded;
    public bool IsActive => Status is S.Funded or S.ItemPurchased or S.InTransit or S.Delivered;

    // ---------------------------------------------------------------- happy path

    /// <summary>Returns false when the order was already funded (idempotent redelivery).</summary>
    public bool MarkFunded(DateTimeOffset now)
    {
        if (Status == S.Funded || FundedAt is not null) return false;
        if (Status != S.AwaitingPayment)
            throw AppException.Conflict("invalid_state", $"Cannot fund an order that is {Status}.");
        Status = S.Funded;
        FundedAt = now;
        Log("funded", null, null, now);
        Touch();
        return true;
    }

    public void MarkPurchased(Guid actorId, Guid? receiptFileId, string? note, DateTimeOffset now)
    {
        RequireTraveler(actorId);
        RequireStatus(S.Funded, "mark the item as secured");
        if (ItemPrice > 0 && receiptFileId is null)
            throw AppException.BadRequest("receipt_required", "Upload the purchase receipt as proof.");

        Status = S.ItemPurchased;
        PurchasedAt = now;
        PurchaseReceiptFileId = receiptFileId;
        Log("item_purchased", actorId, note, now);
        Touch();
    }

    public void MarkInTransit(Guid actorId, string? note, DateTimeOffset now)
    {
        RequireTraveler(actorId);
        RequireStatus(S.ItemPurchased, "mark the order in transit");
        Status = S.InTransit;
        ShippedAt = now;
        Log("in_transit", actorId, note, now);
        Touch();
    }

    public void MarkDelivered(Guid actorId, DateTimeOffset now)
    {
        RequireTraveler(actorId);
        RequireStatus(S.InTransit, "confirm delivery");
        Status = S.Delivered;
        DeliveredAt = now;
        AutoConfirmAt = now + AutoConfirmWindow;
        Log("delivered", actorId, "Handover code verified", now);
        Touch();
    }

    public void Confirm(Guid actorId, DateTimeOffset now)
    {
        if (actorId != RequesterId) throw AppException.Forbidden("Only the requester can confirm receipt.");
        RequireStatus(S.Delivered, "confirm receipt");
        Complete("requester_confirmed", actorId, now);
    }

    public void AutoComplete(DateTimeOffset now)
    {
        if (Status != S.Delivered) return;
        Complete("auto_confirmed", null, now);
    }

    private void Complete(string via, Guid? actorId, DateTimeOffset now)
    {
        Status = S.Completed;
        CompletedAt = now;
        AutoConfirmAt = null;
        Log("completed", actorId, via, now);
        Touch();
    }

    // ---------------------------------------------------------------- cancellation

    /// <summary>
    /// Cancels the order. Returns whether the requester must be refunded (they had already paid).
    /// Once the item is in transit, problems must go through a dispute instead.
    /// </summary>
    public bool Cancel(Guid? actorId, bool isStaff, string reason, DateTimeOffset now)
    {
        if (actorId is { } a && !isStaff && !IsParticipant(a)) throw AppException.Forbidden();

        switch (Status)
        {
            case S.AwaitingPayment:
                break;
            case S.Funded:
                break;
            case S.ItemPurchased:
                // The traveler has already spent money, so the requester cannot walk away unilaterally.
                if (!isStaff && actorId == RequesterId)
                    throw AppException.Conflict("cancel_not_allowed", "The traveler has already purchased your item. Open a dispute if there is a problem.");
                break;
            default:
                throw AppException.Conflict("cancel_not_allowed",
                    Status is S.InTransit or S.Delivered ? "Orders in transit cannot be cancelled. Open a dispute instead." : $"This order is already {Status}.");
        }

        var refund = FundedAt is not null;
        Status = S.Cancelled;
        CancelledAt = now;
        CancelReason = reason;
        Log("cancelled", actorId, reason, now);
        Touch();
        return refund;
    }

    // ---------------------------------------------------------------- disputes and holds

    public void EnterDispute(DateTimeOffset now)
    {
        if (Status == S.Disputed) return;
        if (!(IsActive || Status == S.OnHold))
            throw AppException.Conflict("dispute_not_allowed", $"A dispute cannot be opened while the order is {Status}.");
        StatusBeforeInterruption = Status == S.OnHold ? StatusBeforeInterruption : Status;
        Status = S.Disputed;
        AutoConfirmAt = null;
        Log("disputed", null, null, now);
        Touch();
    }

    /// <summary>Closes a dispute. Money movement is executed by Payments from the DisputeResolved event.</summary>
    public void ResolveDispute(bool refunded, DateTimeOffset now)
    {
        if (Status != S.Disputed) return;
        Status = refunded ? S.Refunded : S.Completed;
        CompletedAt = now;
        Log(refunded ? "refunded" : "completed", null, "Dispute resolved", now);
        Touch();
    }

    public void Hold(string reason, DateTimeOffset now)
    {
        if (!IsActive) return; // unpaid orders are simply left to expire
        StatusBeforeInterruption = Status;
        Status = S.OnHold;
        Log("on_hold", null, reason, now);
        Touch();
    }

    public void ReleaseHold(Guid adminId, DateTimeOffset now)
    {
        if (Status != S.OnHold) throw AppException.Conflict("invalid_state", "The order is not on hold.");
        Status = StatusBeforeInterruption ?? S.Funded;
        StatusBeforeInterruption = null;
        if (Status == S.Delivered) AutoConfirmAt = now + AutoConfirmWindow;
        Log("hold_released", adminId, null, now);
        Touch();
    }

    // ---------------------------------------------------------------- helpers

    private void RequireTraveler(Guid actorId)
    {
        if (actorId != TravelerId) throw AppException.Forbidden("Only the traveler can perform this action.");
    }

    private void RequireStatus(string expected, string action)
    {
        if (Status != expected)
            throw AppException.Conflict("invalid_state", $"You cannot {action} while the order is {Status}.");
    }

    private void Log(string type, Guid? actorId, string? note, DateTimeOffset now) =>
        Timeline.Add(new OrderEvent(Id, type, actorId, note, now));
}

public class OrderEvent
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid OrderId { get; private set; }
    public string Type { get; private set; } = "";
    public Guid? ActorId { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset At { get; private set; }

    private OrderEvent() { }

    public OrderEvent(Guid orderId, string type, Guid? actorId, string? note, DateTimeOffset at)
    {
        OrderId = orderId;
        Type = type;
        ActorId = actorId;
        Note = note;
        At = at;
    }
}
