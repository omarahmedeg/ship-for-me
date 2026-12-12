using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Profiles.Domain;

public enum KycStatus { None, Pending, Approved, Rejected, Required }

public enum DocumentType { Passport, NationalId, DrivingLicense }

public enum SubmissionStatus { Pending, Approved, Rejected }

public class Profile
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string Locale { get; set; } = "en";
    public Guid? AvatarFileId { get; set; }
    public string? Bio { get; set; }
    public string? Country { get; set; }
    public string? City { get; set; }
    public string[] Languages { get; set; } = [];

    public KycStatus KycStatus { get; set; } = KycStatus.None;
    public int TrustScore { get; set; } = TrustScoreCalculator.BaseScore;
    public int RatingSum { get; set; }
    public int RatingCount { get; set; }
    public int CompletedOrders { get; set; }
    public int DisputesLost { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public decimal AverageRating => RatingCount == 0 ? 0 : Math.Round((decimal)RatingSum / RatingCount, 2);
    public bool KycVerified => KycStatus == KycStatus.Approved;

    public void RecalculateTrust(DateTimeOffset now)
    {
        TrustScore = TrustScoreCalculator.Calculate(
            KycVerified, AverageRating, RatingCount, CompletedOrders, DisputesLost, (int)(now - CreatedAt).TotalDays);
        UpdatedAt = now;
    }
}

public class KycSubmission : Entity
{
    public Guid UserId { get; set; }
    public DocumentType DocumentType { get; set; }
    public string CountryOfIssue { get; set; } = "";
    public string DocumentNumberLast4 { get; set; } = "";
    /// <summary>Salted hash used only to detect one identity document being reused across accounts.</summary>
    public string DocumentNumberHash { get; set; } = "";
    public Guid FrontFileId { get; set; }
    public Guid? BackFileId { get; set; }
    public Guid SelfieFileId { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Pending;
    public DateTimeOffset SubmittedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? RejectionReason { get; set; }

    public void Approve(Guid reviewer, DateTimeOffset now)
    {
        EnsurePending();
        Status = SubmissionStatus.Approved;
        ReviewedAt = now;
        ReviewedBy = reviewer;
        RejectionReason = null;
    }

    public void Reject(Guid reviewer, string reason, DateTimeOffset now)
    {
        EnsurePending();
        Status = SubmissionStatus.Rejected;
        ReviewedAt = now;
        ReviewedBy = reviewer;
        RejectionReason = reason;
    }

    private void EnsurePending()
    {
        if (Status != SubmissionStatus.Pending)
            throw AppException.Conflict("already_reviewed", "This submission has already been reviewed.");
    }
}

/// <summary>Local read model of uploaded files so KYC can verify that a user only references their own, clean files.</summary>
public class KnownFile
{
    public Guid FileId { get; set; }
    public Guid OwnerId { get; set; }
    public string Purpose { get; set; } = "";
    public string Status { get; set; } = "";
}

public class UserBlockEntry
{
    public Guid UserId { get; set; }
    public Guid BlockedUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class TrustScoreCalculator
{
    public const int BaseScore = 20;

    /// <summary>
    /// Trust score 0..100. Verified identity and a track record of completed, well-rated orders raise it;
    /// lost disputes lower it sharply. Ratings only count meaningfully after a handful of reviews.
    /// </summary>
    public static int Calculate(bool kycVerified, decimal averageRating, int ratingCount, int completedOrders, int disputesLost, int accountAgeDays)
    {
        double score = BaseScore;
        if (kycVerified) score += 30;

        var ratingWeight = Math.Min(1.0, ratingCount / 5.0);
        score += (double)averageRating / 5.0 * 30 * ratingWeight;

        score += Math.Min(15, completedOrders * 1.5);
        score += Math.Min(5, accountAgeDays / 30.0);
        score -= disputesLost * 15;

        return (int)Math.Clamp(Math.Round(score), 0, 100);
    }
}
