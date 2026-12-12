using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Contracts.Trust;

namespace ShipForMe.Disputes.Domain;

public enum DisputeStatus { Open, UnderReview, Resolved }

public static class DisputeReasons
{
    public static readonly string[] All =
    [
        "item_not_received", "item_not_as_described", "item_damaged", "wrong_item",
        "traveler_unresponsive", "requester_unresponsive", "handover_problem", "other"
    ];
}

public class Dispute : Entity
{
    public static readonly TimeSpan ResponseWindow = TimeSpan.FromHours(72);

    public Guid OrderId { get; private set; }
    public Guid OpenedBy { get; private set; }
    public Guid TravelerId { get; private set; }
    public Guid RequesterId { get; private set; }
    public string Reason { get; private set; } = "";
    public string Currency { get; private set; } = "USD";
    /// <summary>The most that can be refunded: item price plus reward.</summary>
    public decimal MaxRefundable { get; private set; }

    public DisputeStatus Status { get; private set; } = DisputeStatus.Open;
    public Guid? AssignedTo { get; private set; }
    public DateTimeOffset ResponseDueAt { get; private set; }

    public string? Resolution { get; private set; }
    public decimal? RefundAmount { get; private set; }
    public Guid? AtFaultUserId { get; private set; }
    public string? ResolutionNote { get; private set; }
    public Guid? ResolvedBy { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public uint Version { get; private set; }

    public List<DisputeMessage> Messages { get; private set; } = [];

    private Dispute() { }

    public static Dispute Open(OrderSnapshot order, Guid openedBy, string reason, string description, Guid[] fileIds, DateTimeOffset now)
    {
        var d = new Dispute
        {
            OrderId = order.OrderId,
            OpenedBy = openedBy,
            TravelerId = order.TravelerId,
            RequesterId = order.RequesterId,
            Reason = reason,
            Currency = order.Currency,
            MaxRefundable = order.ItemPrice + order.Reward,
            ResponseDueAt = now + ResponseWindow
        };
        d.Messages.Add(new DisputeMessage(d.Id, openedBy, false, false, description, fileIds, now));
        return d;
    }

    public bool IsParticipant(Guid userId) => userId == TravelerId || userId == RequesterId;
    public Guid Counterparty(Guid userId) => userId == TravelerId ? RequesterId : TravelerId;

    public DisputeMessage AddMessage(Guid authorId, bool isStaff, bool isInternal, string body, Guid[] fileIds, DateTimeOffset now)
    {
        if (Status == DisputeStatus.Resolved)
            throw AppException.Conflict("dispute_closed", "This dispute has been resolved.");
        if (!isStaff && !IsParticipant(authorId)) throw AppException.Forbidden();
        if (isInternal && !isStaff) throw AppException.Forbidden();

        var message = new DisputeMessage(Id, authorId, isStaff, isInternal, body, fileIds, now);
        Messages.Add(message);
        if (isStaff && !isInternal && Status == DisputeStatus.Open) Status = DisputeStatus.UnderReview;
        Touch();
        return message;
    }

    public void Assign(Guid staffId)
    {
        if (Status == DisputeStatus.Resolved) throw AppException.Conflict("dispute_closed", "This dispute has been resolved.");
        AssignedTo = staffId;
        Status = DisputeStatus.UnderReview;
        Touch();
    }

    public void Resolve(Guid staffId, string resolution, decimal? refundAmount, Guid? atFaultUserId, string note, DateTimeOffset now)
    {
        if (Status == DisputeStatus.Resolved) throw AppException.Conflict("dispute_closed", "This dispute has already been resolved.");

        if (resolution is not (DisputeResolutions.ReleaseToTraveler or DisputeResolutions.RefundRequester or DisputeResolutions.Split))
            throw AppException.BadRequest("invalid_resolution", "Unknown resolution.");

        if (resolution == DisputeResolutions.Split)
        {
            if (refundAmount is null || refundAmount < 0 || refundAmount > MaxRefundable)
                throw AppException.BadRequest("invalid_refund", $"A split needs a refund between 0 and {MaxRefundable:0.##}.");
        }
        else
        {
            refundAmount = null;
        }

        if (atFaultUserId is { } f && !IsParticipant(f))
            throw AppException.BadRequest("invalid_at_fault", "The user at fault must be a party to the order.");

        Status = DisputeStatus.Resolved;
        Resolution = resolution;
        RefundAmount = refundAmount;
        AtFaultUserId = atFaultUserId;
        ResolutionNote = note;
        ResolvedBy = staffId;
        ResolvedAt = now;
        Touch();
    }
}

public class DisputeMessage
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid DisputeId { get; private set; }
    public Guid AuthorId { get; private set; }
    public bool IsStaff { get; private set; }
    /// <summary>Staff-only notes, never shown to the parties.</summary>
    public bool IsInternal { get; private set; }
    public string Body { get; private set; } = "";
    public Guid[] FileIds { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    private DisputeMessage() { }

    public DisputeMessage(Guid disputeId, Guid authorId, bool isStaff, bool isInternal, string body, Guid[] fileIds, DateTimeOffset createdAt)
    {
        DisputeId = disputeId;
        AuthorId = authorId;
        IsStaff = isStaff;
        IsInternal = isInternal;
        Body = body;
        FileIds = fileIds;
        CreatedAt = createdAt;
    }
}

/// <summary>Local copy of the order facts a dispute needs (from order events).</summary>
public class OrderSnapshot
{
    public Guid OrderId { get; set; }
    public Guid TravelerId { get; set; }
    public Guid RequesterId { get; set; }
    public decimal ItemPrice { get; set; }
    public decimal Reward { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = "";
}
