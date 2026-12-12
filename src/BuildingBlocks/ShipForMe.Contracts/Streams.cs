namespace ShipForMe.Contracts.Streams;

/// <summary>Kafka topic names (durable event streams). RabbitMQ carries workflow messages instead.</summary>
public static class Topics
{
    public const string Audit = "audit.events";
    public const string FraudSignals = "fraud.signals";
    public const string SearchIndex = "search.index";
    public const string Analytics = "analytics.events";
    public const string ChatMessages = "chat.messages";

    public static string DeadLetter(string topic) => $"{topic}.dlt";
}

public record AuditEvent(
    Guid Id, string Service, Guid? ActorId, string? ActorRole, string Action,
    string EntityType, string EntityId, string? Data, DateTimeOffset At);

public static class FraudSignalTypes
{
    public const string LoginSucceeded = "login.succeeded";
    public const string LoginFailed = "login.failed";
    public const string Registered = "user.registered";
    public const string PasswordResetRequested = "password.reset_requested";
    public const string OrderCreated = "order.created";
    public const string PaymentFailed = "payment.failed";
    public const string PaymentSucceeded = "payment.succeeded";
    public const string PayoutRequested = "payout.requested";
    public const string ChatFlagged = "chat.flagged";
    public const string DisputeOpened = "dispute.opened";
    public const string HandoverCodeFailed = "handover.code_failed";
    public const string OfferCreated = "offer.created";
}

public record FraudSignal(
    Guid? UserId, string Type, string? IpAddress, string? DeviceId,
    decimal? Value, string? Country, Dictionary<string, string>? Data, DateTimeOffset At);

public record AnalyticsEvent(
    string Name, Guid? UserId, Guid? OrderId, decimal? Amount, string? Currency,
    Dictionary<string, string>? Dimensions, DateTimeOffset At);

public record ChatMessageArchived(Guid ConversationId, Guid MessageId, Guid SenderId, string Body, bool Flagged, DateTimeOffset At);

public record SearchDocumentChanged(string Kind, string Id, bool Deleted, string? Payload, DateTimeOffset At);
