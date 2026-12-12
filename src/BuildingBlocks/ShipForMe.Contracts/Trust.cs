namespace ShipForMe.Contracts.Trust;

public static class DisputeResolutions
{
    public const string ReleaseToTraveler = "ReleaseToTraveler";
    public const string RefundRequester = "RefundRequester";
    public const string Split = "Split";
}

public record DisputeOpened(Guid DisputeId, Guid OrderId, Guid OpenedBy, Guid TravelerId, Guid RequesterId, string Reason);

public record DisputeResolved(
    Guid DisputeId, Guid OrderId, Guid TravelerId, Guid RequesterId,
    string Resolution, decimal? RefundAmount, Guid? AtFaultUserId, string? Note);

public record ReviewSubmitted(Guid ReviewId, Guid OrderId, Guid ReviewerId, Guid RevieweeId, int Rating, DateTimeOffset At);

public record ChatMessageFlagged(Guid ConversationId, Guid MessageId, Guid SenderId, string Reason);

public record FraudAlertRaised(Guid AlertId, Guid? UserId, Guid? OrderId, string Rule, string Severity, int Score);

public record FileScanned(Guid FileId, Guid OwnerId, string Purpose, string Status);
