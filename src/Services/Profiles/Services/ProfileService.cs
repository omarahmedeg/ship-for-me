using System.Security.Cryptography;
using System.Text;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Media;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Contracts.Streams;
using ShipForMe.Profiles.Contracts;
using ShipForMe.Profiles.Data;
using ShipForMe.Profiles.Domain;

namespace ShipForMe.Profiles.Services;

public sealed class ProfileService(
    ProfilesDb db, IPublishEndpoint bus, IAuditLog audit, IFraudSignals fraud, IConfiguration config, TimeProvider clock)
{
    /// <summary>"Omar Hassan Ali" becomes "Omar A." for places strangers can see.</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => "Member",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}."
        };
    }

    public static ProfileDto ToDto(Profile p) => new(
        p.UserId, p.FullName, p.AvatarFileId, p.Bio, p.Country, p.City, p.Languages, p.KycStatus.ToString(),
        p.TrustScore, p.AverageRating, p.RatingCount, p.CompletedOrders, p.CreatedAt);

    public async Task<Profile> GetRequiredAsync(Guid userId, CancellationToken ct) =>
        await db.Profiles.SingleOrDefaultAsync(p => p.UserId == userId, ct) ?? throw AppException.NotFound("Profile", userId);

    /// <summary>Recomputes the trust score and tells other services (Matching, Trips, Requests) about it.</summary>
    public async Task RecalculateAndPublishAsync(Profile profile, CancellationToken ct = default)
    {
        profile.RecalculateTrust(clock.GetUtcNow());
        await bus.Publish(new TrustScoreChanged(
            profile.UserId, profile.TrustScore, profile.AverageRating, profile.RatingCount,
            profile.CompletedOrders, profile.KycVerified), ct);
    }

    // ---------------------------------------------------------------- KYC

    public async Task<KycSubmission> SubmitKycAsync(Guid userId, SubmitKycRequest req, CancellationToken ct)
    {
        var profile = await GetRequiredAsync(userId, ct);
        if (profile.KycStatus == KycStatus.Approved)
            throw AppException.Conflict("already_verified", "Your identity is already verified.");
        if (profile.KycStatus == KycStatus.Pending)
            throw AppException.Conflict("kyc_pending", "Your verification is already under review.");

        await EnsureFileAsync(req.FrontFileId, userId, FilePurposes.KycDocument, ct);
        if (req.BackFileId is { } back) await EnsureFileAsync(back, userId, FilePurposes.KycDocument, ct);
        await EnsureFileAsync(req.SelfieFileId, userId, FilePurposes.KycSelfie, ct);

        var normalized = new string(req.DocumentNumber.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (normalized.Length < 4) throw AppException.BadRequest("invalid_document", "The document number is invalid.");
        var hash = HashDocument(req.CountryOfIssue, req.DocumentType, normalized);

        // One identity document must not unlock several accounts.
        var reused = await db.KycSubmissions.AnyAsync(s =>
            s.DocumentNumberHash == hash && s.UserId != userId && s.Status == SubmissionStatus.Approved, ct);
        if (reused)
        {
            fraud.Emit("kyc.duplicate_document", userId);
            await db.SaveChangesAsync(ct);
            throw AppException.Conflict("document_already_used", "This document is already linked to another account.");
        }

        var submission = new KycSubmission
        {
            UserId = userId,
            DocumentType = req.DocumentType,
            CountryOfIssue = req.CountryOfIssue.ToUpperInvariant(),
            DocumentNumberLast4 = normalized[^4..],
            DocumentNumberHash = hash,
            FrontFileId = req.FrontFileId,
            BackFileId = req.BackFileId,
            SelfieFileId = req.SelfieFileId,
            SubmittedAt = clock.GetUtcNow()
        };
        db.KycSubmissions.Add(submission);
        profile.KycStatus = KycStatus.Pending;
        profile.UpdatedAt = clock.GetUtcNow();

        await bus.Publish(new KycSubmitted(userId, submission.Id, clock.GetUtcNow()), ct);
        await bus.Publish(new NotificationRequested(userId, "kyc.submitted", new() { ["name"] = profile.FullName }), ct);
        audit.Record("kyc.submitted", "kyc", submission.Id.ToString(), actorId: userId);

        await db.SaveChangesAsync(ct);
        return submission;
    }

    public async Task ApproveAsync(Guid submissionId, Guid reviewerId, CancellationToken ct)
    {
        var submission = await db.KycSubmissions.SingleOrDefaultAsync(s => s.Id == submissionId, ct)
                         ?? throw AppException.NotFound("KYC submission", submissionId);
        var profile = await GetRequiredAsync(submission.UserId, ct);

        submission.Approve(reviewerId, clock.GetUtcNow());
        profile.KycStatus = KycStatus.Approved;

        await bus.Publish(new KycApproved(profile.UserId, clock.GetUtcNow()), ct);
        await RecalculateAndPublishAsync(profile, ct);
        await bus.Publish(new NotificationRequested(profile.UserId, "kyc.approved", new() { ["name"] = profile.FullName }), ct);
        audit.Record("kyc.approved", "kyc", submissionId.ToString(), new { userId = profile.UserId }, reviewerId);

        await db.SaveChangesAsync(ct);
    }

    public async Task RejectAsync(Guid submissionId, Guid reviewerId, string reason, CancellationToken ct)
    {
        var submission = await db.KycSubmissions.SingleOrDefaultAsync(s => s.Id == submissionId, ct)
                         ?? throw AppException.NotFound("KYC submission", submissionId);
        var profile = await GetRequiredAsync(submission.UserId, ct);

        submission.Reject(reviewerId, reason, clock.GetUtcNow());
        profile.KycStatus = KycStatus.Rejected;
        profile.UpdatedAt = clock.GetUtcNow();

        await bus.Publish(new KycRejected(profile.UserId, reason, clock.GetUtcNow()), ct);
        await bus.Publish(new NotificationRequested(profile.UserId, "kyc.rejected",
            new() { ["name"] = profile.FullName, ["reason"] = reason }), ct);
        audit.Record("kyc.rejected", "kyc", submissionId.ToString(), new { userId = profile.UserId, reason }, reviewerId);

        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureFileAsync(Guid fileId, Guid userId, string purpose, CancellationToken ct)
    {
        var file = await db.KnownFiles.AsNoTracking().SingleOrDefaultAsync(f => f.FileId == fileId, ct);
        if (file is null || file.OwnerId != userId || file.Purpose != purpose)
            throw AppException.BadRequest("invalid_file", "One of the uploaded files could not be found.");
        if (file.Status != FileStatuses.Clean)
            throw AppException.BadRequest("file_not_ready", "An uploaded file has not passed security checks yet. Please retry in a moment.");
    }

    private string HashDocument(string country, DocumentType type, string number)
    {
        var salt = config["Kyc:DocumentHashSalt"] ?? "";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}|{country.ToUpperInvariant()}|{type}|{number}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
