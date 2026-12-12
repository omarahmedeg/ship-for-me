namespace ShipForMe.Contracts.Identity;

public record UserRegistered(Guid UserId, string Email, string FullName, string? Phone, string Locale, DateTimeOffset At);

public record UserContactChanged(Guid UserId, string Email, string? Phone, string Locale, string FullName);

public record UserBlocked(Guid UserId, string Reason, Guid? ByAdminId, DateTimeOffset At);

public record UserUnblocked(Guid UserId, DateTimeOffset At);

/// <summary>Command sent by the Fraud service (or an admin) to lock an account.</summary>
public record BlockUserCommand(Guid UserId, string Reason, string Source);
