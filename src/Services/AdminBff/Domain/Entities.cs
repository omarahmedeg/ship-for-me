namespace ShipForMe.AdminBff.Domain;

/// <summary>Immutable record of a sensitive action anywhere in the platform (fed from the Kafka audit stream).</summary>
public class AuditRecord
{
    public Guid Id { get; set; }
    public string Service { get; set; } = "";
    public Guid? ActorId { get; set; }
    public string? ActorRole { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? DataJson { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Daily rollup of an analytics event name (and currency for money-bearing events).</summary>
public class DailyMetric
{
    public DateOnly Day { get; set; }
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "";
    public long Count { get; set; }
    public decimal Amount { get; set; }
}

public class FeatureFlag
{
    public string Key { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    /// <summary>When enabled, 0-100% of users get the feature (stable per user).</summary>
    public int RolloutPercent { get; set; } = 100;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedBy { get; set; }
}
