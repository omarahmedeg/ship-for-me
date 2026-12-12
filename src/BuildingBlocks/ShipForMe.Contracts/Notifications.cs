namespace ShipForMe.Contracts.Notifications;

public static class Channels
{
    public const string InApp = "inapp";
    public const string Email = "email";
    public const string Sms = "sms";
    public const string Push = "push";
}

/// <summary>
/// Any service can request a notification. The Notifications service owns templates,
/// localisation, user preferences and channel delivery.
/// </summary>
public record NotificationRequested(
    Guid UserId,
    string Type,
    Dictionary<string, string>? Data = null,
    string? ToEmail = null,
    string? ToPhone = null,
    string[]? Channels = null);
