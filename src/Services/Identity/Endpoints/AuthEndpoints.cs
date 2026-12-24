using Microsoft.AspNetCore.Http.HttpResults;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Identity.Contracts;
using ShipForMe.Identity.Services;

namespace ShipForMe.Identity.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/register", async Task<Created<UserDto>> (RegisterRequest req, AuthService auth, CancellationToken ct) =>
        {
            var user = await auth.RegisterAsync(req, ct);
            return TypedResults.Created($"/account/me", user);
        }).WithValidation<RegisterRequest>().AllowAnonymous();

        group.MapPost("/login", async (LoginRequest req, AuthService auth, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await auth.LoginAsync(req, ClientInfo.From(http), ct)))
            .WithValidation<LoginRequest>().AllowAnonymous();

        group.MapPost("/google", async (GoogleLoginRequest req, GoogleSignInService google, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await google.SignInAsync(req, ClientInfo.From(http), ct)))
            .WithValidation<GoogleLoginRequest>().AllowAnonymous();

        group.MapPost("/google/two-factor", async (GoogleTwoFactorRequest req, GoogleSignInService google, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await google.CompleteTwoFactorAsync(req, ClientInfo.From(http), ct)))
            .WithValidation<GoogleTwoFactorRequest>().AllowAnonymous();

        group.MapPost("/refresh", async (RefreshRequest req, AuthService auth, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await auth.RefreshAsync(req.RefreshToken, ClientInfo.From(http), ct))).AllowAnonymous();

        group.MapPost("/logout", async (LogoutRequest req, AuthService auth, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            await auth.LogoutAsync(user.RequiredUserId, http.User.FindFirst("jti")?.Value, req.RefreshToken, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization();

        group.MapPost("/verify-email", async (VerifyEmailRequest req, AuthService auth) =>
        {
            await auth.VerifyEmailAsync(req);
            return TypedResults.NoContent();
        }).AllowAnonymous();

        group.MapPost("/resend-verification", async (EmailRequest req, AuthService auth, CancellationToken ct) =>
        {
            await auth.ResendVerificationAsync(req.Email, ct);
            return TypedResults.Accepted((string?)null);
        }).AllowAnonymous();

        group.MapPost("/forgot-password", async (EmailRequest req, AuthService auth, HttpContext http, CancellationToken ct) =>
        {
            await auth.ForgotPasswordAsync(req.Email, ClientInfo.From(http), ct);
            return TypedResults.Accepted((string?)null);
        }).AllowAnonymous();

        group.MapPost("/reset-password", async (ResetPasswordRequest req, AuthService auth, CancellationToken ct) =>
        {
            await auth.ResetPasswordAsync(req, ct);
            return TypedResults.NoContent();
        }).WithValidation<ResetPasswordRequest>().AllowAnonymous();
    }
}
