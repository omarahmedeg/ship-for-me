namespace ShipForMe.Contracts.Orders;

public static class OrderStatuses
{
    public const string AwaitingPayment = "AwaitingPayment";
    public const string Funded = "Funded";
    public const string ItemPurchased = "ItemPurchased";
    public const string InTransit = "InTransit";
    public const string Delivered = "Delivered";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string Disputed = "Disputed";
    public const string Refunded = "Refunded";
    public const string OnHold = "OnHold";
}

public record OrderCreated(
    Guid OrderId, Guid OfferId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    decimal ItemPrice, decimal Reward, decimal WeightKg, string Currency, DateTimeOffset PaymentDeadline);

/// <summary>Published on every order transition. Read models and notification flows follow it.</summary>
public record OrderStatusChanged(
    Guid OrderId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    string Status, string PreviousStatus, DateTimeOffset At);

/// <summary>
/// The order was cancelled before delivery. When <see cref="RefundRequired"/> is true the requester has paid
/// and Payments must refund the escrow.
/// </summary>
public record OrderCancelled(
    Guid OrderId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    string Reason, bool RefundRequired);

/// <summary>The delivery was confirmed (by the requester or automatically). Payments releases the escrow.</summary>
public record OrderCompleted(
    Guid OrderId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId, DateTimeOffset At);

/// <summary>Trips could not reserve the required capacity for a new order.</summary>
public record CapacityReservationFailed(Guid OrderId, string Reason);

/// <summary>Command sent by Fraud to freeze an order pending manual review.</summary>
public record HoldOrderCommand(Guid OrderId, string Reason, string Source);
