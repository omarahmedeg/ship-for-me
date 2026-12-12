using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Fraud.Domain;

public enum Severity { Low, Medium, High, Critical }
public enum AlertStatus { Open, Confirmed, Dismissed }

public class RiskProfile
{
    public Guid UserId { get; set; }
    /// <summary>0 (clean) to 100 (certain fraud). Decays with time when no new incidents occur.</summary>
    public int Score { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastIncidentAt { get; set; }
    public int AlertCount { get; set; }

    public int DecayedScore(DateTimeOffset now, int decayPerDay)
    {
        var since = LastIncidentAt ?? UpdatedAt;
        var days = (int)Math.Floor((now - since).TotalDays);
        return Math.Max(0, Score - Math.Max(0, days) * decayPerDay);
    }
}

public class FraudAlert : Entity
{
    public Guid? UserId { get; set; }
    public Guid? OrderId { get; set; }
    public string Rule { get; set; } = "";
    public Severity Severity { get; set; }
    public int ScoreDelta { get; set; }
    public string Details { get; set; } = "";
    public string? IpAddress { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.Open;
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }

    public void Review(AlertStatus status, Guid staffId, string? note, DateTimeOffset now)
    {
        if (Status != AlertStatus.Open) throw AppException.Conflict("already_reviewed", "This alert has already been reviewed.");
        Status = status;
        ReviewedBy = staffId;
        ReviewedAt = now;
        ReviewNote = note;
        Touch();
    }
}

public static class BlockKinds
{
    public const string Ip = "ip";
    public const string Device = "device";
    public static readonly string[] All = [Ip, Device];
}

public class BlockListEntry : Entity
{
    public string Kind { get; set; } = BlockKinds.Ip;
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
    public Guid? CreatedBy { get; set; }
}
