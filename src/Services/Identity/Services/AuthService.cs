using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Streams;
using ShipForMe.Identity.Contracts;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;

namespace ShipForMe.Identity.Services;

public sealed class AuthService(
    UserManager<AppUser> users,
    IdentityDb db,
    TokenService tokens,
    IRateLimiter limiter,
    ITokenDenylist denylist,
    IPublishEndpoint bus,
    IFraudSignals fraud,
    IAnalytics analytics,
    IAuditLog audit,
    IConfiguration config,
    IDistributedLock locks,
    IDistributedCache cache,
    IDataProtectionProvider dataProtection,
    TimeProvider clock)
{
    private static readonly TimeSpan RefreshReuseGrace = TimeSpan.FromSeconds(10);
    private bool RequireConfirmedEmail => config.GetValue("Identity:RequireConfirmedEmail", true);
    private string WebBaseUrl => config["App:WebBaseUrl"] ?? "http://localhost:3000";

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    // ------------------------------------------------------------------ registration

    public async Task<UserDto> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var email = NormalizeEmail(req.Email);
        if (await users.FindByEmailAsync(email) is not null)
            throw AppException.Conflict("email_taken", "An account with this email already exists.");

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            FullName = req.FullName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim(),
            Locale = req.Locale ?? "en"
        };

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var created = await users.CreateAsync(user, req.Password);
        if (!created.Succeeded)
            throw AppException.BadRequest("weak_password", string.Join(" ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Roles.User);

        await bus.Publish(new UserRegistered(user.Id, email, user.FullName, user.PhoneNumber, user.Locale, clock.GetUtcNow()), ct);
        await QueueEmailVerificationAsync(user, ct);

        fraud.Emit(FraudSignalTypes.Registered, user.Id);
        analytics.Track("user.registered", user.Id);
        audit.Record("user.registered", "user", user.Id.ToString(), actorId: user.Id);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await ToDtoAsync(user);
    }

    public async Task ResendVerificationAsync(string rawEmail, CancellationToken ct)
    {
        var email = NormalizeEmail(rawEmail);
        var limit = await limiter.TryAcquireAsync($"verify-email:{email}", 3, TimeSpan.FromHours(1));
        if (!limit.Allowed) return; // never reveal anything

        var user = await users.FindByEmailAsync(email);
        if (user is null || user.EmailConfirmed || user.IsBlocked) return;

        await QueueEmailVerificationAsync(user, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task VerifyEmailAsync(VerifyEmailRequest req)
    {
        var user = await users.FindByIdAsync(req.UserId.ToString())
                   ?? throw AppException.BadRequest("invalid_token", "The verification link is invalid or has expired.");
        if (user.EmailConfirmed) return;

        var result = await users.ConfirmEmailAsync(user, DecodeToken(req.Token));
        if (!result.Succeeded)
            throw AppException.BadRequest("invalid_token", "The verification link is invalid or has expired.");
    }

    // ------------------------------------------------------------------ login / tokens

    // Same error for "no such email" and "wrong password" (no account enumeration). It has its own code so the UI can say
    // "incorrect email or password" and point to sign-up, instead of the generic 401 "session expired" message.
    private static AppException InvalidCredentials() => new(401, "invalid_credentials", "Email or password is incorrect.");

    public async Task<AuthResponse> LoginAsync(LoginRequest req, ClientInfo client, CancellationToken ct)
    {
        var email = NormalizeEmail(req.Email);

        var byIp = await limiter.TryAcquireAsync($"login:ip:{client.Ip}", 40, TimeSpan.FromMinutes(15));
        var byEmail = await limiter.TryAcquireAsync($"login:email:{email}", 15, TimeSpan.FromMinutes(15));
        if (!byIp.Allowed || !byEmail.Allowed)
            throw AppException.TooManyRequests("Too many login attempts. Please wait a few minutes.");

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            FailedLogin(null, email);
            await db.SaveChangesAsync(ct);
            throw InvalidCredentials();
        }

        if (user.IsBlocked)
            throw AppException.Forbidden("This account has been suspended. Please contact support.");

        if (await users.IsLockedOutAsync(user))
            throw new AppException(423, "account_locked", "Too many failed attempts. The account is temporarily locked.");

        if (!await users.CheckPasswordAsync(user, req.Password))
        {
            await users.AccessFailedAsync(user);
            FailedLogin(user.Id, email);
            await db.SaveChangesAsync(ct);
            throw InvalidCredentials();
        }

        if (RequireConfirmedEmail && !user.EmailConfirmed)
            throw AppException.Forbidden("Please verify your email address before signing in.");

        if (user.TwoFactorEnabled)
        {
            var provided = !string.IsNullOrWhiteSpace(req.TwoFactorCode) || !string.IsNullOrWhiteSpace(req.RecoveryCode);
            if (!provided)
                return new AuthResponse(null, null, 0, RequiresTwoFactor: true, null);

            await VerifySecondFactorAsync(user, req.TwoFactorCode, req.RecoveryCode, ct);
        }

        await limiter.ResetAsync($"login:email:{email}");
        return await CompleteLoginAsync(user, "auth.login", client, ct);
    }

    /// <summary>Checks an authenticator or recovery code. Wrong codes count towards the account lockout.</summary>
    internal async Task VerifySecondFactorAsync(AppUser user, string? twoFactorCode, string? recoveryCode, CancellationToken ct)
    {
        var ok = !string.IsNullOrWhiteSpace(twoFactorCode)
            ? await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, twoFactorCode.Replace(" ", ""))
            : (await users.RedeemTwoFactorRecoveryCodeAsync(user, (recoveryCode ?? "").Trim())).Succeeded;
        if (ok) return;

        await users.AccessFailedAsync(user);
        FailedLogin(user.Id, user.Email!);
        await db.SaveChangesAsync(ct);
        throw AppException.Unauthorized("The two-factor code is incorrect.");
    }

    /// <summary>Issues the session once every factor has been checked, whichever way the user signed in.</summary>
    internal async Task<AuthResponse> CompleteLoginAsync(AppUser user, string auditAction, ClientInfo client, CancellationToken ct)
    {
        await users.ResetAccessFailedCountAsync(user);
        user.LastLoginAt = clock.GetUtcNow();
        await users.UpdateAsync(user);

        var response = await IssueSessionAsync(user, Guid.NewGuid(), client, ct);

        fraud.Emit(FraudSignalTypes.LoginSucceeded, user.Id);
        audit.Record(auditAction, "user", user.Id.ToString(), actorId: user.Id);
        await db.SaveChangesAsync(ct);
        return response;
    }

    /// <summary>
    /// Refresh tokens rotate, so two concurrent uses of one token (two browser tabs, or two web replicas that each saw an
    /// expired access token) must not look like theft. Refreshes of the same token are serialised across replicas, and the
    /// winner's response is kept (encrypted, a few seconds) so the loser receives the same new tokens instead of an error.
    /// </summary>
    public async Task<AuthResponse> RefreshAsync(string rawToken, ClientInfo client, CancellationToken ct)
    {
        var hash = TokenService.Hash(rawToken);
        var protector = dataProtection.CreateProtector("identity.refresh-replay");
        var cacheKey = $"refresh-result:{hash}";

        await using var _ = await locks.AcquireAsync($"refresh:{hash}", TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(5));

        if (await cache.GetStringAsync(cacheKey, ct) is { } cached)
        {
            try { return JsonSerializer.Deserialize<AuthResponse>(protector.Unprotect(cached))!; }
            catch (CryptographicException) { /* key rotated or entry damaged: fall through to the normal path */ }
        }

        var result = await RefreshCoreAsync(rawToken, hash, client, ct);
        await cache.SetStringAsync(cacheKey, protector.Protect(JsonSerializer.Serialize(result)),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = RefreshReuseGrace }, ct);
        return result;
    }

    private async Task<AuthResponse> RefreshCoreAsync(string rawToken, string hash, ClientInfo client, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct)
                    ?? throw AppException.Unauthorized("The session is no longer valid.");

        if (token.RevokedAt is not null)
        {
            // A rotated token showing up again: either a harmless double-submit or a stolen token.
            if (token.ReplacedByTokenId is not null && now - token.RevokedAt < RefreshReuseGrace)
                throw AppException.Conflict("refresh_in_flight", "A refresh is already in progress. Retry shortly.");

            if (token.ReplacedByTokenId is not null)
            {
                await RevokeFamilyAsync(token.UserId, token.FamilyId, "reuse_detected", ct);
                fraud.Emit("refresh.reuse_detected", token.UserId);
                await db.SaveChangesAsync(ct);
            }
            throw AppException.Unauthorized("The session is no longer valid.");
        }

        if (token.ExpiresAt <= now) throw AppException.Unauthorized("The session has expired.");

        var user = await users.FindByIdAsync(token.UserId.ToString())
                   ?? throw AppException.Unauthorized("The session is no longer valid.");
        if (user.IsBlocked)
        {
            await RevokeFamilyAsync(user.Id, token.FamilyId, "user_blocked", ct);
            await db.SaveChangesAsync(ct);
            throw AppException.Forbidden("This account has been suspended. Please contact support.");
        }

        var (raw, next) = tokens.CreateRefreshToken(user.Id, token.FamilyId, client);
        token.RevokedAt = now;
        token.ReplacedByTokenId = next.Id;
        token.RevokedReason = "rotated";
        db.RefreshTokens.Add(next);

        var roles = await users.GetRolesAsync(user);
        var access = tokens.CreateAccessToken(user, roles, token.FamilyId);
        await db.SaveChangesAsync(ct);

        return new AuthResponse(access.Token, raw, tokens.AccessTokenSeconds, false, await ToDtoAsync(user, roles));
    }

    public async Task LogoutAsync(Guid userId, string? jti, string? rawRefreshToken, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            var hash = TokenService.Hash(rawRefreshToken);
            var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
            if (token is not null) await RevokeFamilyAsync(userId, token.FamilyId, "logout", ct);
        }

        if (!string.IsNullOrEmpty(jti))
            await denylist.RevokeTokenAsync(jti, TimeSpan.FromMinutes(tokens.AccessTokenSeconds / 60.0 + 1));

        await db.SaveChangesAsync(ct);
    }

    public async Task RevokeAllSessionsAsync(Guid userId, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);
    }

    // ------------------------------------------------------------------ password reset

    public async Task ForgotPasswordAsync(string rawEmail, ClientInfo client, CancellationToken ct)
    {
        var email = NormalizeEmail(rawEmail);
        var byEmail = await limiter.TryAcquireAsync($"forgot:email:{email}", 3, TimeSpan.FromHours(1));
        var byIp = await limiter.TryAcquireAsync($"forgot:ip:{client.Ip}", 10, TimeSpan.FromHours(1));
        if (!byEmail.Allowed || !byIp.Allowed) return; // silent: never confirm whether an account exists

        var user = await users.FindByEmailAsync(email);
        fraud.Emit(FraudSignalTypes.PasswordResetRequested, user?.Id);

        if (user is not null && !user.IsBlocked)
        {
            var token = EncodeToken(await users.GeneratePasswordResetTokenAsync(user));
            var link = $"{WebBaseUrl}/reset-password?userId={user.Id}&token={token}";
            await bus.Publish(new NotificationRequested(user.Id, "auth.reset_password",
                new() { ["name"] = user.FullName, ["link"] = link }, ToEmail: user.Email, Channels: [Channels.Email]), ct);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(req.UserId.ToString())
                   ?? throw AppException.BadRequest("invalid_token", "The reset link is invalid or has expired.");

        var result = await users.ResetPasswordAsync(user, DecodeToken(req.Token), req.NewPassword);
        if (!result.Succeeded)
        {
            var weak = result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal));
            throw AppException.BadRequest(weak ? "weak_password" : "invalid_token",
                weak ? string.Join(" ", result.Errors.Select(e => e.Description)) : "The reset link is invalid or has expired.");
        }

        await users.ResetAccessFailedCountAsync(user);
        await RevokeAllSessionsAsync(user.Id, "password_reset", ct);
        await bus.Publish(new NotificationRequested(user.Id, "auth.password_changed",
            new() { ["name"] = user.FullName }, ToEmail: user.Email, Channels: [Channels.Email]), ct);
        audit.Record("auth.password_reset", "user", user.Id.ToString(), actorId: user.Id);
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ helpers

    private async Task<AuthResponse> IssueSessionAsync(AppUser user, Guid familyId, ClientInfo client, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var (raw, entity) = tokens.CreateRefreshToken(user.Id, familyId, client);
        db.RefreshTokens.Add(entity);
        var access = tokens.CreateAccessToken(user, roles, familyId);
        await db.SaveChangesAsync(ct);
        return new AuthResponse(access.Token, raw, tokens.AccessTokenSeconds, false, await ToDtoAsync(user, roles));
    }

    private async Task RevokeFamilyAsync(Guid userId, Guid familyId, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);
    }

    private void FailedLogin(Guid? userId, string email) =>
        fraud.Emit(FraudSignalTypes.LoginFailed, userId, data: new() { ["identifier"] = ShortHash(email) });

    private async Task QueueEmailVerificationAsync(AppUser user, CancellationToken ct)
    {
        var token = EncodeToken(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = $"{WebBaseUrl}/verify-email?userId={user.Id}&token={token}";
        await bus.Publish(new NotificationRequested(user.Id, "auth.verify_email",
            new() { ["name"] = user.FullName, ["link"] = link }, ToEmail: user.Email, Channels: [Channels.Email]), ct);
    }

    public async Task<UserDto> ToDtoAsync(AppUser user, IList<string>? roles = null)
    {
        roles ??= await users.GetRolesAsync(user);
        return new UserDto(user.Id, user.Email!, user.FullName, user.PhoneNumber, user.EmailConfirmed,
            user.PhoneNumberConfirmed, user.TwoFactorEnabled, user.Locale, [.. roles], user.CreatedAt);
    }

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string DecodeToken(string token)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { throw AppException.BadRequest("invalid_token", "The link is invalid or has expired."); }
    }

    private static string ShortHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16].ToLowerInvariant();
}
