using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Notifications.Domain;

public class Notification : Entity
{
    public Guid UserId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Url { get; set; }
    public string? DataJson { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public class NotificationPreference
{
    public Guid UserId { get; set; }
    public bool Email { get; set; } = true;
    public bool Sms { get; set; }
    public bool Push { get; set; } = true;
}

/// <summary>Where and how to reach a user (kept current from identity events).</summary>
public class UserContact
{
    public Guid UserId { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Locale { get; set; } = "en";
    public string? FullName { get; set; }
}

public class DeviceToken : Entity
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = "";
    public string Platform { get; set; } = "web";
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
}
