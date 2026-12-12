using FluentValidation;
using ShipForMe.Profiles.Domain;

namespace ShipForMe.Profiles.Contracts;

public record ProfileDto(
    Guid UserId, string FullName, Guid? AvatarFileId, string? Bio, string? Country, string? City, string[] Languages,
    string KycStatus, int TrustScore, decimal AverageRating, int RatingCount, int CompletedOrders, DateTimeOffset MemberSince);

public record MyProfileDto(ProfileDto Profile, string Email, string? Phone, string Locale);

public record ProfileSummaryDto(Guid UserId, string FullName, Guid? AvatarFileId, int TrustScore, bool KycVerified);

public record UpdateProfileRequest(string? Bio, string? Country, string? City, string[]? Languages, Guid? AvatarFileId);

public record SubmitKycRequest(
    DocumentType DocumentType, string CountryOfIssue, string DocumentNumber,
    Guid FrontFileId, Guid? BackFileId, Guid SelfieFileId);

public record BatchRequest(Guid[] Ids);

public record KycSubmissionDto(
    Guid Id, Guid UserId, string FullName, string Email, string DocumentType, string CountryOfIssue,
    string DocumentNumberLast4, Guid FrontFileId, Guid? BackFileId, Guid SelfieFileId, string Status,
    DateTimeOffset SubmittedAt, DateTimeOffset? ReviewedAt, string? RejectionReason);

public record RejectKycRequest(string Reason);

public class UpdateProfileValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.Bio).MaximumLength(1000);
        RuleFor(x => x.Country).Length(2).Matches("^[A-Za-z]{2}$").When(x => !string.IsNullOrEmpty(x.Country));
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Languages).Must(l => l is null || l.Length <= 10).WithMessage("At most 10 languages.");
    }
}

public class SubmitKycValidator : AbstractValidator<SubmitKycRequest>
{
    public SubmitKycValidator()
    {
        RuleFor(x => x.DocumentType).IsInEnum();
        RuleFor(x => x.CountryOfIssue).NotEmpty().Length(2).Matches("^[A-Za-z]{2}$");
        RuleFor(x => x.DocumentNumber).NotEmpty().MinimumLength(4).MaximumLength(30);
        RuleFor(x => x.FrontFileId).NotEmpty();
        RuleFor(x => x.SelfieFileId).NotEmpty();
        RuleFor(x => x.BackFileId).NotEmpty().When(x => x.DocumentType != DocumentType.Passport)
            .WithMessage("The back of the document is required.");
    }
}

public class RejectKycValidator : AbstractValidator<RejectKycRequest>
{
    public RejectKycValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}
