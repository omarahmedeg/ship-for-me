using System.Security.Cryptography;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Streams;
using ShipForMe.Identity.Contracts;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;

namespace ShipForMe.Identity.Services;

/// <summary>Sign-in and sign-up with Google. Accounts are matched by Google's stable user id, then linked by email.</summary>
public sealed class GoogleSignInService(
    IGoogleAuthClient google,
    AuthService auth,
    UserManager<AppUser> users,
    IdentityDb db,
    IRateLimiter limiter,
    IPublishEndpoint bus,
    IFraudSignals fraud,
    IAnalytics analytics,
    IAuditLog audit,
    IDataProtectionProvider dataProtection,
    TimeProvider clock)
{
    private const string Provider = "Google";
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(5);

    private ITimeLimitedDataProtector Tickets => dataProtection.CreateProtector("identity.google-two-factor").ToTimeLimitedDataProtector();

    public async Task<AuthResponse> SignInAsync(GoogleLoginRequest req, ClientInfo client, CancellationToken ct)
    {
        await LimitAsync(client);

        var profile = await google.ExchangeAsync(req.Code, req.CodeVerifier, req.RedirectUri, req.Nonce, ct);
        var user = await users.FindByLoginAsync(Provider, profile.Subject) ?? await LinkOrCreateAsync(profile, req.Locale, ct);

        EnsureNotBlocked(user);

        // Google replaces the password, not the second factor.
        if (user.TwoFactorEnabled)
            return new AuthResponse(null, null, 0, RequiresTwoFactor: true, null, Tickets.Protect(user.Id.ToString(), TicketLifetime));

        return await auth.CompleteLoginAsync(user, "auth.login_google", client, ct);
    }

    public async Task<AuthResponse> CompleteTwoFactorAsync(GoogleTwoFactorRequest req, ClientInfo client, CancellationToken ct)
    {
        await LimitAsync(client);

        string userId;
        try { userId = Tickets.Unprotect(req.Ticket); }
        catch (CryptographicException) { throw TicketExpired(); }

        var user = await users.FindByIdAsync(userId) ?? throw TicketExpired();
        EnsureNotBlocked(user);
        if (await users.IsLockedOutAsync(user))
            throw new AppException(423, "account_locked", "Too many failed attempts. The account is temporarily locked.");

        await auth.VerifySecondFactorAsync(user, req.TwoFactorCode, req.RecoveryCode, ct);
        return await auth.CompleteLoginAsync(user, "auth.login_google", client, ct);
    }

    private async Task<AppUser> LinkOrCreateAsync(GoogleProfile profile, string? locale, CancellationToken ct)
    {
        if (!profile.EmailVerified)
            throw AppException.Forbidden("google_email_unverified", "Verify your email address with Google first.");

        var email = AuthService.NormalizeEmail(profile.Email);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var user = await users.FindByEmailAsync(email);
        if (user is null) user = await CreateAsync(profile, email, locale, ct);
        else await PrepareExistingAsync(user, profile, ct);

        Check(await users.AddLoginAsync(user, new UserLoginInfo(Provider, profile.Subject, Provider)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return user;
    }

    private async Task<AppUser> CreateAsync(GoogleProfile profile, string email, string? locale, CancellationToken ct)
    {
        var name = string.IsNullOrWhiteSpace(profile.Name) ? email.Split('@')[0] : profile.Name.Trim();
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = name[..Math.Min(name.Length, 200)],
            Locale = locale == "ar" ? "ar" : "en"
        };
        Check(await users.CreateAsync(user));
        Check(await users.AddToRoleAsync(user, Roles.User));

        await bus.Publish(new UserRegistered(user.Id, email, user.FullName, null, user.Locale, clock.GetUtcNow()), ct);
        fraud.Emit(FraudSignalTypes.Registered, user.Id);
        analytics.Track("user.registered", user.Id);
        audit.Record("user.registered", "user", user.Id.ToString(), actorId: user.Id);
        return user;
    }

    private async Task PrepareExistingAsync(AppUser user, GoogleProfile profile, CancellationToken ct)
    {
        EnsureNotBlocked(user);
        if (!profile.GoogleOwnsMailbox)
            throw AppException.Conflict("google_link_required", "An account with this email already exists. Log in with your password.");

        if (!user.EmailConfirmed)
        {
            // Nobody proved they own this address when the account was made, so it may have been set up by someone else to
            // wait for the real owner. Google has now proved who that is: drop every credential that was set before.
            if (await users.HasPasswordAsync(user)) Check(await users.RemovePasswordAsync(user));
            if (user.TwoFactorEnabled)
            {
                Check(await users.SetTwoFactorEnabledAsync(user, false));
                Check(await users.ResetAuthenticatorKeyAsync(user));
            }
            await auth.RevokeAllSessionsAsync(user.Id, "google_linked", ct);
            user.EmailConfirmed = true;
            Check(await users.UpdateAsync(user));
        }
        audit.Record("auth.google_linked", "user", user.Id.ToString(), actorId: user.Id);
    }

    private async Task LimitAsync(ClientInfo client)
    {
        var byIp = await limiter.TryAcquireAsync($"login:ip:{client.Ip}", 40, TimeSpan.FromMinutes(15));
        if (!byIp.Allowed) throw AppException.TooManyRequests("Too many login attempts. Please wait a few minutes.");
    }

    private static void EnsureNotBlocked(AppUser user)
    {
        if (user.IsBlocked) throw AppException.Forbidden("account_suspended", "This account has been suspended. Please contact support.");
    }

    private static AppException TicketExpired() => new(401, "google_expired", "The sign-in took too long. Please start again.");

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Google sign-in could not update the account: " + string.Join(", ", result.Errors.Select(e => e.Code)));
    }
}
