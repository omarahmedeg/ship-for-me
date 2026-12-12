using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Matching.Domain;

public enum OfferStatus { Pending, Accepted, Rejected, Withdrawn, Expired, Superseded }

public class Offer : Entity
{
    public const int MaxRevisions = 10;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(48);

    public Guid TripId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid TravelerId { get; private set; }
    public Guid RequesterId { get; private set; }
    public decimal Reward { get; private set; }
    public string Currency { get; private set; } = "USD";
    /// <summary>The participant whose proposal is currently on the table; the other participant must respond.</summary>
    public Guid ProposedBy { get; private set; }
    public OfferStatus Status { get; private set; } = OfferStatus.Pending;
    public string? Message { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int RevisionCount { get; private set; }
    public uint Version { get; private set; }

    public List<OfferRevision> Revisions { get; private set; } = [];

    private Offer() { }

    public static Offer Create(
        Guid tripId, Guid requestId, Guid travelerId, Guid requesterId, Guid proposedBy,
        decimal reward, string currency, string? message, DateTimeOffset now)
    {
        var offer = new Offer
        {
            TripId = tripId,
            RequestId = requestId,
            TravelerId = travelerId,
            RequesterId = requesterId,
            ProposedBy = proposedBy,
            Reward = reward,
            Currency = currency,
            Message = message?.Trim(),
            ExpiresAt = now + Lifetime,
            RevisionCount = 1
        };
        offer.Revisions.Add(new OfferRevision(offer.Id, 1, proposedBy, reward, offer.Message, now));
        return offer;
    }

    public bool IsParticipant(Guid userId) => userId == TravelerId || userId == RequesterId;

    public Guid CounterpartyOf(Guid userId) => userId == TravelerId ? RequesterId : TravelerId;

    public bool IsAwaiting(Guid userId) => Status == OfferStatus.Pending && IsParticipant(userId) && userId != ProposedBy;

    public void Counter(Guid userId, decimal reward, string? message, DateTimeOffset now)
    {
        EnsureResponder(userId, now);
        if (RevisionCount >= MaxRevisions)
            throw AppException.Conflict("negotiation_limit", "The negotiation limit has been reached. Accept or reject the offer.");

        Reward = reward;
        Message = message?.Trim();
        ProposedBy = userId;
        RevisionCount++;
        ExpiresAt = now + Lifetime;
        Revisions.Add(new OfferRevision(Id, RevisionCount, userId, reward, Message, now));
        Touch();
    }

    public void Accept(Guid userId, DateTimeOffset now)
    {
        EnsureResponder(userId, now);
        Status = OfferStatus.Accepted;
        Touch();
    }

    public void Reject(Guid userId, DateTimeOffset now)
    {
        EnsureResponder(userId, now);
        Status = OfferStatus.Rejected;
        Touch();
    }

    public void Withdraw(Guid userId)
    {
        if (Status != OfferStatus.Pending) throw AppException.Conflict("offer_closed", "This offer is no longer open.");
        if (userId != ProposedBy) throw AppException.Forbidden("Only the person who made the current proposal can withdraw it.");
        Status = OfferStatus.Withdrawn;
        Touch();
    }

    public void Expire()
    {
        if (Status != OfferStatus.Pending) return;
        Status = OfferStatus.Expired;
        Touch();
    }

    public void Supersede()
    {
        if (Status != OfferStatus.Pending) return;
        Status = OfferStatus.Superseded;
        Touch();
    }

    private void EnsureResponder(Guid userId, DateTimeOffset now)
    {
        if (!IsParticipant(userId)) throw AppException.Forbidden("You are not part of this offer.");
        if (Status != OfferStatus.Pending) throw AppException.Conflict("offer_closed", "This offer is no longer open.");
        if (ExpiresAt <= now) throw AppException.Conflict("offer_expired", "This offer has expired.");
        if (userId == ProposedBy) throw AppException.Conflict("not_your_turn", "Waiting for the other person to respond.");
    }
}

public class OfferRevision
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid OfferId { get; private set; }
    public int Number { get; private set; }
    public Guid ProposedBy { get; private set; }
    public decimal Reward { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset At { get; private set; }

    private OfferRevision() { }

    public OfferRevision(Guid offerId, int number, Guid proposedBy, decimal reward, string? message, DateTimeOffset at)
    {
        OfferId = offerId;
        Number = number;
        ProposedBy = proposedBy;
        Reward = reward;
        Message = message;
        At = at;
    }
}
