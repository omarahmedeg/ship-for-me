using MassTransit;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Identity.Contracts;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;
using ShipForMe.Identity.Services;

namespace ShipForMe.Identity.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/account").WithTags("Account").RequireAuthorization();

        group.MapGet("/me", async (ICurrentUser current, UserManager<AppUser> users, AuthService auth) =>
        {
            var user = await RequireUserAsync(current, users);
            return TypedResults.Ok(await auth.ToDtoAsync(user));
        });

        group.MapPut("/me", async (UpdateProfileRequest req, ICurrentUser current, UserManager<AppUser> users,
            AuthService auth, IdentityDb db, IPublishEndpoint bus, CancellationToken ct) =>
        {
            var user = await RequireUserAsync(current, users);
            user.FullName = req.FullName.Trim();
            user.Locale = req.Locale;
            await users.UpdateAsync(user);
            await bus.Publish(new UserContactChanged(user.Id, user.Email!, user.PhoneNumber, user.Locale, user.FullName), ct);
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(await auth.ToDtoAsync(user));
        }).WithValidation<UpdateProfileRequest>();

        group.MapPost("/change-password", async (ChangePasswordRequest req, ICurrentUser current, UserManager<AppUser> users,
            AuthService auth, IPublishEndpoint bus, IdentityDb db, CancellationToken ct) =>
        {
            var user = await RequireUserAsync(current, users);
            var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!result.Succeeded)
                throw AppException.BadRequest("password_change_failed", string.Join(" ", result.Errors.Select(e => e.Description)));

            await auth.RevokeAllSessionsAsync(user.Id, "password_changed", ct);
            await bus.Publish(new NotificationRequested(user.Id, "auth.password_changed",
                new() { ["name"] = user.FullName }, ToEmail: user.Email, Channels: [Channels.Email]), ct);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        }).WithValidation<ChangePasswordRequest>();

        // ---------------------------------------------------------------- sessions
        group.MapGet("/sessions", async (ICurrentUser current, HttpContext http, IdentityDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var userId = current.RequiredUserId;
            var now = clock.GetUtcNow();
            var sid = http.User.FindFirst("sid")?.Value;
            var active = await db.RefreshTokens.AsNoTracking()
                .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync(ct);

            return TypedResults.Ok(active.Select(t => new SessionDto(
                t.FamilyId, t.UserAgent, t.IpAddress, t.CreatedAt, t.ExpiresAt, t.FamilyId.ToString() == sid)));
        });

        group.MapDelete("/sessions/{familyId:guid}", async (Guid familyId, ICurrentUser current, IdentityDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var userId = current.RequiredUserId;
            var now = clock.GetUtcNow();
            await db.RefreshTokens
                .Where(t => t.UserId == userId && t.FamilyId == familyId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "user_revoked"), ct);
            return TypedResults.NoContent();
        });

        // ---------------------------------------------------------------- two-factor (TOTP)
        group.MapPost("/2fa/setup", async (ICurrentUser current, UserManager<AppUser> users) =>
        {
            var user = await RequireUserAsync(current, users);
            if (user.TwoFactorEnabled) throw AppException.Conflict("2fa_enabled", "Two-factor authentication is already enabled.");

            await users.ResetAuthenticatorKeyAsync(user);
            var key = await users.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("Authenticator key missing.");
            var uri = $"otpauth://totp/ShipForMe:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer=ShipForMe&digits=6";
            return TypedResults.Ok(new TwoFactorSetupResponse(key, uri));
        });

        group.MapPost("/2fa/enable", async (CodeRequest req, ICurrentUser current, UserManager<AppUser> users) =>
        {
            var user = await RequireUserAsync(current, users);
            var valid = await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, req.Code.Replace(" ", ""));
            if (!valid) throw AppException.BadRequest("invalid_code", "The code is incorrect.");

            await users.SetTwoFactorEnabledAsync(user, true);
            var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
            return TypedResults.Ok(new RecoveryCodesResponse([.. codes]));
        });

        group.MapPost("/2fa/disable", async (DisableTwoFactorRequest req, ICurrentUser current, UserManager<AppUser> users) =>
        {
            var user = await RequireUserAsync(current, users);
            if (!await users.CheckPasswordAsync(user, req.Password))
                throw AppException.BadRequest("invalid_password", "The password is incorrect.");
            if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, req.Code.Replace(" ", "")))
                throw AppException.BadRequest("invalid_code", "The code is incorrect.");

            await users.SetTwoFactorEnabledAsync(user, false);
            await users.ResetAuthenticatorKeyAsync(user);
            return TypedResults.NoContent();
        });

        // ---------------------------------------------------------------- phone verification
        group.MapPost("/phone/otp", async (PhoneRequest req, ICurrentUser current, UserManager<AppUser> users,
            PhoneOtpService otp, IPublishEndpoint bus, IdentityDb db, CancellationToken ct) =>
        {
            var user = await RequireUserAsync(current, users);
            var phone = req.Phone.Trim();
            var code = await otp.IssueAsync(user.Id, phone);
            await bus.Publish(new NotificationRequested(user.Id, "auth.phone_otp",
                new() { ["code"] = code }, ToPhone: phone, Channels: [Channels.Sms]), ct);
            await db.SaveChangesAsync(ct);
            return TypedResults.Accepted((string?)null);
        }).WithValidation<PhoneRequest>();

        group.MapPost("/phone/verify", async (PhoneVerifyRequest req, ICurrentUser current, UserManager<AppUser> users,
            PhoneOtpService otp, IPublishEndpoint bus, IdentityDb db, CancellationToken ct) =>
        {
            var user = await RequireUserAsync(current, users);
            var phone = req.Phone.Trim();
            await otp.VerifyAsync(user.Id, phone, req.Code.Trim());

            user.PhoneNumber = phone;
            user.PhoneNumberConfirmed = true;
            await users.UpdateAsync(user);
            await bus.Publish(new UserContactChanged(user.Id, user.Email!, user.PhoneNumber, user.Locale, user.FullName), ct);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });
    }

    private static async Task<AppUser> RequireUserAsync(ICurrentUser current, UserManager<AppUser> users) =>
        await users.FindByIdAsync(current.RequiredUserId.ToString()) ?? throw AppException.Unauthorized();
}

public record PhoneVerifyRequest(string Phone, string Code);
