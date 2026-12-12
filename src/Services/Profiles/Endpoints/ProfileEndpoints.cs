using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Profiles.Contracts;
using ShipForMe.Profiles.Data;
using ShipForMe.Profiles.Domain;
using ShipForMe.Profiles.Services;

namespace ShipForMe.Profiles.Endpoints;

public static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        // Visible to anyone (including signed-out visitors), so it only carries what a stranger needs to judge trust:
        // first name plus last initial, no avatar, no contact details.
        app.MapGet("/profiles/public/{userId:guid}", async (Guid userId, ProfileService service, CancellationToken ct) =>
        {
            var p = ProfileService.ToDto(await service.GetRequiredAsync(userId, ct));
            return TypedResults.Ok(p with { FullName = ProfileService.ShortName(p.FullName), AvatarFileId = null });
        }).WithTags("Profiles").AllowAnonymous();

        var group = app.MapGroup("/profiles").WithTags("Profiles").RequireAuthorization();

        group.MapGet("/me", async (ICurrentUser user, ProfileService service, CancellationToken ct) =>
        {
            var p = await service.GetRequiredAsync(user.RequiredUserId, ct);
            return TypedResults.Ok(new MyProfileDto(ProfileService.ToDto(p), p.Email, p.Phone, p.Locale));
        });

        group.MapPut("/me", async (UpdateProfileRequest req, ICurrentUser user, ProfileService service, ProfilesDb db, CancellationToken ct) =>
        {
            var p = await service.GetRequiredAsync(user.RequiredUserId, ct);
            p.Bio = req.Bio?.Trim();
            p.Country = req.Country?.ToUpperInvariant();
            p.City = req.City?.Trim();
            p.Languages = req.Languages?.Select(l => l.Trim().ToLowerInvariant()).Where(l => l.Length > 0).Distinct().ToArray() ?? [];
            if (req.AvatarFileId is { } avatar)
            {
                var ok = await db.KnownFiles.AnyAsync(f => f.FileId == avatar && f.OwnerId == p.UserId && f.Purpose == "avatar" && f.Status == "Clean", ct);
                if (!ok) throw AppException.BadRequest("invalid_file", "The avatar file could not be found.");
                p.AvatarFileId = avatar;
            }
            p.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(new MyProfileDto(ProfileService.ToDto(p), p.Email, p.Phone, p.Locale));
        }).WithValidation<UpdateProfileRequest>();

        group.MapGet("/{userId:guid}", async (Guid userId, ProfileService service, CancellationToken ct) =>
            TypedResults.Ok(ProfileService.ToDto(await service.GetRequiredAsync(userId, ct))));

        group.MapPost("/batch", async (BatchRequest req, ProfilesDb db, CancellationToken ct) =>
        {
            var ids = req.Ids.Distinct().Take(50).ToList();
            var rows = await db.Profiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(ct);
            return TypedResults.Ok(rows.Select(p => new ProfileSummaryDto(p.UserId, p.FullName, p.AvatarFileId, p.TrustScore, p.KycVerified)));
        });

        // ------------------------------------------------------------ personal block list
        group.MapGet("/me/blocks", async (ICurrentUser user, ProfilesDb db, CancellationToken ct) =>
        {
            var me = user.RequiredUserId;
            var ids = await db.UserBlocks.Where(b => b.UserId == me).Select(b => b.BlockedUserId).ToListAsync(ct);
            var profiles = await db.Profiles.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(ct);
            return TypedResults.Ok(profiles.Select(p => new ProfileSummaryDto(p.UserId, p.FullName, p.AvatarFileId, p.TrustScore, p.KycVerified)));
        });

        group.MapPost("/me/blocks/{otherId:guid}", async (Guid otherId, ICurrentUser user, ProfilesDb db, IPublishEndpoint bus, CancellationToken ct) =>
        {
            var me = user.RequiredUserId;
            if (otherId == me) throw AppException.BadRequest("self_block", "You cannot block yourself.");
            if (!await db.UserBlocks.AnyAsync(b => b.UserId == me && b.BlockedUserId == otherId, ct))
            {
                db.UserBlocks.Add(new UserBlockEntry { UserId = me, BlockedUserId = otherId });
                await bus.Publish(new UserBlockListChanged(me, otherId, true), ct);
                await db.SaveChangesAsync(ct);
            }
            return TypedResults.NoContent();
        });

        group.MapDelete("/me/blocks/{otherId:guid}", async (Guid otherId, ICurrentUser user, ProfilesDb db, IPublishEndpoint bus, CancellationToken ct) =>
        {
            var me = user.RequiredUserId;
            var entry = await db.UserBlocks.SingleOrDefaultAsync(b => b.UserId == me && b.BlockedUserId == otherId, ct);
            if (entry is not null)
            {
                db.UserBlocks.Remove(entry);
                await bus.Publish(new UserBlockListChanged(me, otherId, false), ct);
                await db.SaveChangesAsync(ct);
            }
            return TypedResults.NoContent();
        });
    }
}
