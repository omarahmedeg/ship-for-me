using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Chat.Domain;

public class Conversation : Entity
{
    public Guid TravelerId { get; set; }
    public Guid RequesterId { get; set; }
    public Guid TripId { get; set; }
    public Guid RequestId { get; set; }
    /// <summary>The latest offer between the two for this trip and request.</summary>
    public Guid? OfferId { get; set; }
    public Guid? OrderId { get; set; }

    /// <summary>Once the order is funded the money is safe in escrow, so sharing contact details is no longer a leak.</summary>
    public bool PaymentSecured { get; set; }
    public bool Closed { get; set; }
    public DateTimeOffset? ReadOnlyAfter { get; set; }

    public DateTimeOffset LastMessageAt { get; set; } = DateTimeOffset.UtcNow;
    public string? LastMessagePreview { get; set; }
    public DateTimeOffset TravelerLastReadAt { get; set; } = DateTimeOffset.MinValue;
    public DateTimeOffset RequesterLastReadAt { get; set; } = DateTimeOffset.MinValue;

    public bool IsParticipant(Guid userId) => userId == TravelerId || userId == RequesterId;
    public Guid PeerOf(Guid userId) => userId == TravelerId ? RequesterId : TravelerId;
    public bool IsReadOnly(DateTimeOffset now) => Closed || (ReadOnlyAfter is { } t && now > t);
    public DateTimeOffset LastReadAt(Guid userId) => userId == TravelerId ? TravelerLastReadAt : RequesterLastReadAt;

    public void MarkRead(Guid userId, DateTimeOffset now)
    {
        if (userId == TravelerId) TravelerLastReadAt = now; else RequesterLastReadAt = now;
    }

    public void Touch(DateTimeOffset at, string preview)
    {
        LastMessageAt = at;
        LastMessagePreview = preview;
        base.Touch();
    }
}

public class ChatMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }
    public string Body { get; set; } = "";
    public Guid[] FileIds { get; set; } = [];
    public DateTimeOffset SentAt { get; set; }
}

/// <summary>A message that was blocked by moderation. Kept for the trust and safety team, never delivered.</summary>
public class FlaggedMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }
    public string Body { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool Reviewed { get; set; }
    public DateTimeOffset At { get; set; }
}

public class UserName
{
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
}

public class BlockedUser
{
    public Guid UserId { get; set; }
}

public class BlockEdge
{
    public Guid UserId { get; set; }
    public Guid OtherUserId { get; set; }
}
