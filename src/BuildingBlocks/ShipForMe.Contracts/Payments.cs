namespace ShipForMe.Contracts.Payments;

public record FundsHeld(Guid OrderId, Guid PaymentId, Guid RequesterId, decimal Amount, string Currency, DateTimeOffset At);

public record FundsHoldFailed(Guid OrderId, string Reason);

public record EscrowReleased(
    Guid OrderId, Guid TravelerId, decimal TravelerAmount, decimal PlatformRevenue, string Currency, DateTimeOffset At);

public record PaymentRefunded(Guid OrderId, Guid RequesterId, decimal Amount, string Currency, DateTimeOffset At);

public record PayoutStatusChanged(Guid PayoutId, Guid UserId, decimal Amount, string Currency, string Status, string? Note);
