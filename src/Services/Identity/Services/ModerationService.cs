using MassTransit;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;

namespace ShipForMe.Identity.Services;

/// <summary>Blocks and unblocks accounts. Used by admins and by the Fraud service's <c>BlockUserCommand</c>.</summary>
public sealed class ModerationService(
    UserManager<AppUser> users,
    IdentityDb db,
    AuthService auth,
    ITokenDenylist denylist,
    IPublishEndpoint bus,
    IAuditLog audit,
    IOptions<JwtOptions> jwt,
    TimeProvider clock)
{
    public async Task BlockAsync(Guid userId, string reason, Guid? byAdminId, string source, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw AppException.NotFound("User", userId);
        if (user.IsBlocked) return;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        user.IsBlocked = true;
        user.BlockedReason = reason;
        user.BlockedAt = clock.GetUtcNow();
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        await users.UpdateAsync(user);
        await users.UpdateSecurityStampAsync(user);
        await auth.RevokeAllSessionsAsync(userId, "user_blocked", ct);

        await bus.Publish(new UserBlocked(userId, reason, byAdminId, clock.GetUtcNow()), ct);
        await bus.Publish(new NotificationRequested(userId, "account.blocked",
            new() { ["name"] = user.FullName, ["reason"] = reason }, ToEmail: user.Email, Channels: [Channels.Email]), ct);
        audit.Record("user.blocked", "user", userId.ToString(), new { reason, source }, byAdminId);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        // Existing access tokens stop working immediately instead of at expiry.
        await denylist.RevokeUserAsync(userId, TimeSpan.FromDays(jwt.Value.RefreshTokenDays + 1));
    }

    public async Task UnblockAsync(Guid userId, Guid? byAdminId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw AppException.NotFound("User", userId);
        if (!user.IsBlocked) return;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        user.IsBlocked = false;
        user.BlockedReason = null;
        user.BlockedAt = null;
        user.LockoutEnd = null;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);

        await bus.Publish(new UserUnblocked(userId, clock.GetUtcNow()), ct);
        audit.Record("user.unblocked", "user", userId.ToString(), actorId: byAdminId);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await denylist.RestoreUserAsync(userId);
    }
}
