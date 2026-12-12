using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Profiles.Contracts;
using ShipForMe.Profiles.Data;
using ShipForMe.Profiles.Domain;
using ShipForMe.Profiles.Services;

namespace ShipForMe.Profiles.Endpoints;

public static class KycEndpoints
{
    public static void MapKycEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/kyc").WithTags("KYC").RequireAuthorization();

        group.MapPost("/", async (SubmitKycRequest req, ICurrentUser user, ProfileService service, CancellationToken ct) =>
        {
            var submission = await service.SubmitKycAsync(user.RequiredUserId, req, ct);
            return TypedResults.Accepted($"/kyc/me", new { submission.Id, Status = submission.Status.ToString() });
        }).WithValidation<SubmitKycRequest>();

        group.MapGet("/me", async (ICurrentUser user, ProfilesDb db, CancellationToken ct) =>
        {
            var me = user.RequiredUserId;
            var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == me, ct)
                          ?? throw AppException.NotFound("Profile", me);
            var latest = await db.KycSubmissions.AsNoTracking()
                .Where(s => s.UserId == me).OrderByDescending(s => s.SubmittedAt).FirstOrDefaultAsync(ct);

            return TypedResults.Ok(new
            {
                status = profile.KycStatus.ToString(),
                submittedAt = latest?.SubmittedAt,
                reviewedAt = latest?.ReviewedAt,
                rejectionReason = latest?.Status == SubmissionStatus.Rejected ? latest.RejectionReason : null
            });
        });

        var admin = app.MapGroup("/admin/kyc").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, int? page, int? pageSize, ProfilesDb db, CancellationToken ct) =>
        {
            var query = from s in db.KycSubmissions.AsNoTracking()
                        join p in db.Profiles.AsNoTracking() on s.UserId equals p.UserId
                        select new { s, p };

            var parsed = Enum.TryParse<SubmissionStatus>(status, true, out var st) ? st : SubmissionStatus.Pending;
            query = query.Where(x => x.s.Status == parsed);

            // Oldest first so reviewers work the queue in order.
            var ordered = parsed == SubmissionStatus.Pending ? query.OrderBy(x => x.s.SubmittedAt) : query.OrderByDescending(x => x.s.ReviewedAt);
            var result = await ordered.ToPagedAsync(x => ToDto(x.s, x.p), page, pageSize, ct);
            return TypedResults.Ok(result);
        });

        admin.MapGet("/{id:guid}", async (Guid id, ProfilesDb db, CancellationToken ct) =>
        {
            var s = await db.KycSubmissions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
                    ?? throw AppException.NotFound("KYC submission", id);
            var p = await db.Profiles.AsNoTracking().SingleAsync(x => x.UserId == s.UserId, ct);
            return TypedResults.Ok(ToDto(s, p));
        });

        admin.MapPost("/{id:guid}/approve", async (Guid id, ICurrentUser user, ProfileService service, CancellationToken ct) =>
        {
            await service.ApproveAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });

        admin.MapPost("/{id:guid}/reject", async (Guid id, RejectKycRequest req, ICurrentUser user, ProfileService service, CancellationToken ct) =>
        {
            await service.RejectAsync(id, user.RequiredUserId, req.Reason, ct);
            return TypedResults.NoContent();
        }).WithValidation<RejectKycRequest>();
    }

    private static KycSubmissionDto ToDto(KycSubmission s, Profile p) => new(
        s.Id, s.UserId, p.FullName, p.Email, s.DocumentType.ToString(), s.CountryOfIssue, s.DocumentNumberLast4,
        s.FrontFileId, s.BackFileId, s.SelfieFileId, s.Status.ToString(), s.SubmittedAt, s.ReviewedAt, s.RejectionReason);
}
