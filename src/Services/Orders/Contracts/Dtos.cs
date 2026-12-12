using FluentValidation;

namespace ShipForMe.Orders.Contracts;

public record TimelineEntryDto(string Type, Guid? ActorId, string? Note, DateTimeOffset At);

public record OrderDto(
    Guid Id, Guid OfferId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    decimal ItemPrice, decimal Reward, decimal WeightKg, string Currency, string Status,
    DateTimeOffset PaymentDeadline, DateTimeOffset? AutoConfirmAt,
    DateTimeOffset? FundedAt, DateTimeOffset? DeliveredAt, DateTimeOffset? CompletedAt,
    string? CancelReason, Guid? PurchaseReceiptFileId, string YourRole,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public record OrderDetailDto(OrderDto Order, IReadOnlyList<TimelineEntryDto> Timeline);

/// <summary>Only the requester ever receives the code.</summary>
public record HandoverCodeDto(string Code);

public record MarkPurchasedRequest(Guid? ReceiptFileId, string? Note);
public record MarkInTransitRequest(string? Note);
public record VerifyHandoverRequest(string Code);
public record CancelOrderRequest(string Reason);
public record AdminReasonRequest(string Reason);

public class MarkPurchasedValidator : AbstractValidator<MarkPurchasedRequest>
{
    public MarkPurchasedValidator() => RuleFor(x => x.Note).MaximumLength(500);
}

public class MarkInTransitValidator : AbstractValidator<MarkInTransitRequest>
{
    public MarkInTransitValidator() => RuleFor(x => x.Note).MaximumLength(500);
}

public class VerifyHandoverValidator : AbstractValidator<VerifyHandoverRequest>
{
    public VerifyHandoverValidator() => RuleFor(x => x.Code).NotEmpty().Matches(@"^\d{6}$").WithMessage("The code must be 6 digits.");
}

public class CancelOrderValidator : AbstractValidator<CancelOrderRequest>
{
    public CancelOrderValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}

public class AdminReasonValidator : AbstractValidator<AdminReasonRequest>
{
    public AdminReasonValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}
