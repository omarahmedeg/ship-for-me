using FluentValidation;

namespace ShipForMe.Identity.Contracts;

public record RegisterRequest(string Email, string Password, string FullName, string? Phone, string? Locale);
public record LoginRequest(string Email, string Password, string? TwoFactorCode, string? RecoveryCode);
public record GoogleLoginRequest(string Code, string CodeVerifier, string RedirectUri, string Nonce, string? Locale);
public record GoogleTwoFactorRequest(string Ticket, string? TwoFactorCode, string? RecoveryCode);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string? RefreshToken);
public record VerifyEmailRequest(Guid UserId, string Token);
public record EmailRequest(string Email);
public record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record UpdateProfileRequest(string FullName, string Locale);
public record CodeRequest(string Code);
public record DisableTwoFactorRequest(string Password, string Code);
public record PhoneRequest(string Phone);
public record BlockUserRequest(string Reason);
public record SetRoleRequest(string Role);

public record UserDto(
    Guid Id, string Email, string FullName, string? Phone, bool EmailConfirmed, bool PhoneConfirmed,
    bool TwoFactorEnabled, string Locale, string[] Roles, DateTimeOffset CreatedAt);

public record AuthResponse(
    string? AccessToken, string? RefreshToken, int ExpiresIn, bool RequiresTwoFactor, UserDto? User, string? TwoFactorTicket = null);

public record SessionDto(Guid Id, string? UserAgent, string? IpAddress, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, bool Current);

public record TwoFactorSetupResponse(string SharedKey, string OtpAuthUri);
public record RecoveryCodesResponse(string[] RecoveryCodes);

public record AdminUserDto(
    Guid Id, string Email, string FullName, string? Phone, bool EmailConfirmed, bool PhoneConfirmed, bool TwoFactorEnabled,
    bool IsBlocked, string? BlockedReason, string[] Roles, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public static class PhoneRules
{
    /// <summary>E.164 format: + followed by 8 to 15 digits.</summary>
    public const string Pattern = @"^\+[1-9]\d{7,14}$";
}

public class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(10).MaximumLength(128);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).Matches(PhoneRules.Pattern).When(x => !string.IsNullOrWhiteSpace(x.Phone))
            .WithMessage("Phone must be in international format, e.g. +201001234567.");
        RuleFor(x => x.Locale).Must(l => l is null or "en" or "ar").WithMessage("Locale must be 'en' or 'ar'.");
    }
}

public class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public class GoogleLoginValidator : AbstractValidator<GoogleLoginRequest>
{
    public GoogleLoginValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.CodeVerifier).NotEmpty().Length(43, 128);
        RuleFor(x => x.RedirectUri).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Nonce).NotEmpty().MaximumLength(128);
    }
}

public class GoogleTwoFactorValidator : AbstractValidator<GoogleTwoFactorRequest>
{
    public GoogleTwoFactorValidator()
    {
        RuleFor(x => x.Ticket).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.TwoFactorCode).NotEmpty().When(x => string.IsNullOrWhiteSpace(x.RecoveryCode));
    }
}

public class ResetPasswordValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(10).MaximumLength(128);
    }
}

public class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(10).MaximumLength(128);
    }
}

public class PhoneValidator : AbstractValidator<PhoneRequest>
{
    public PhoneValidator() => RuleFor(x => x.Phone).NotEmpty().Matches(PhoneRules.Pattern);
}

public class UpdateProfileValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Locale).Must(l => l is "en" or "ar");
    }
}

public class BlockUserValidator : AbstractValidator<BlockUserRequest>
{
    public BlockUserValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}
