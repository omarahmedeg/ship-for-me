using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Reviews.Domain;

public class Review : Entity
{
    public Guid OrderId { get; set; }
    public Guid ReviewerId { get; set; }
    public Guid RevieweeId { get; set; }
    /// <summary>The role the reviewee played in the order: "traveler" or "requester".</summary>
    public string RevieweeRole { get; set; } = "";
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public bool CommentHidden { get; set; }
    public Guid? HiddenBy { get; set; }
}

/// <summary>Local copy of the order facts needed to decide who may review and when (from order events).</summary>
public class OrderInfo
{
    public Guid OrderId { get; set; }
    public Guid TravelerId { get; set; }
    public Guid RequesterId { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Public display name ("Omar A.") so reviews never expose full names.</summary>
public class UserName
{
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
}
