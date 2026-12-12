using FluentValidation;
using ShipForMe.Notifications.Domain;

namespace ShipForMe.Notifications.Contracts;

public record NotificationDto(Guid Id, string Type, string Title, string Body, string? Url, bool Read, DateTimeOffset CreatedAt)
{
    public static NotificationDto From(Notification n) => new(n.Id, n.Type, n.Title, n.Body, n.Url, n.ReadAt is not null, n.CreatedAt);
}

public record UnreadCountDto(int Count);
public record PreferencesDto(bool Email, bool Sms, bool Push);
public record RegisterDeviceRequest(string Token, string Platform);
public record PushConfigDto(string PublicKey);

public class PreferencesValidator : AbstractValidator<PreferencesDto> { }

public class RegisterDeviceValidator : AbstractValidator<RegisterDeviceRequest>
{
    public RegisterDeviceValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.Platform).Must(p => p is "web" or "android" or "ios");
    }
}
