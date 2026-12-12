namespace ShipForMe.Contracts.Profiles;

public record KycSubmitted(Guid UserId, Guid SubmissionId, DateTimeOffset At);

public record KycApproved(Guid UserId, DateTimeOffset At);

public record KycRejected(Guid UserId, string Reason, DateTimeOffset At);

/// <summary>Published whenever a user's reputation changes. Read by Matching, Trips and Requests.</summary>
public record TrustScoreChanged(Guid UserId, int TrustScore, decimal AverageRating, int RatingCount, int CompletedOrders, bool KycVerified);

/// <summary>Command sent by Fraud to force a user to re-verify identity.</summary>
public record RequireStepUpKycCommand(Guid UserId, string Reason);

/// <summary>A user added or removed someone from their personal block list. Matching and Chat honour it.</summary>
public record UserBlockListChanged(Guid UserId, Guid OtherUserId, bool Blocked);
