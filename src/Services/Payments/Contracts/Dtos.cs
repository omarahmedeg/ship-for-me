using FluentValidation;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Contracts;

public record QuoteDto(decimal ItemPrice, decimal Reward, decimal ServiceFee, decimal Total, decimal TravelerCommission, decimal TravelerReceives, string Currency);

public record PaymentDto(
    Guid OrderId, string Status, string Currency, decimal ItemPrice, decimal Reward, decimal ServiceFee, decimal Total,
    decimal? TravelerCommission, decimal? TravelerReceives, decimal RefundedAmount, DateTimeOffset Deadline,
    DateTimeOffset? HeldAt, DateTimeOffset? SettledAt, string? LastError);

public record CheckoutDto(Guid OrderId, string Provider, string? PublishableKey, string ClientSecret, decimal Amount, string Currency);

public record WalletBalanceDto(string Currency, decimal Available, decimal Pending, decimal InPayout);
public record WalletDto(IReadOnlyList<WalletBalanceDto> Balances);

public record WalletTransactionDto(Guid Id, string Type, string Reference, Guid? OrderId, decimal Amount, string Currency, DateTimeOffset At);

public record PayoutDto(
    Guid Id, Guid UserId, decimal Amount, string Currency, string Status, string Method, string Destination,
    string? Note, string? ExternalReference, DateTimeOffset CreatedAt, DateTimeOffset? ProcessedAt);

public record RequestPayoutRequest(decimal Amount, string Currency, string Method, string Destination);
public record MarkPaidRequest(string Reference);
public record ReasonRequest(string Reason);

public record LedgerEntryDto(string Reference, string Type, string Account, decimal Amount, string Currency, DateTimeOffset At);

public record CurrencyFinanceDto(string Currency, decimal PlatformRevenue, decimal Escrow, decimal Wallets, decimal PayoutsPending, decimal Imbalance);
public record FinanceSummaryDto(IReadOnlyList<CurrencyFinanceDto> Currencies, bool Balanced);

public class RequestPayoutValidator : AbstractValidator<RequestPayoutRequest>
{
    public RequestPayoutValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(100_000);
        RuleFor(x => x.Currency).Length(3);
        RuleFor(x => x.Method).Must(m => PayoutMethods.Allowed.Contains(m)).WithMessage("Unsupported payout method.");
        RuleFor(x => x.Destination).NotEmpty().MinimumLength(5).MaximumLength(200);
    }
}

public class MarkPaidValidator : AbstractValidator<MarkPaidRequest>
{
    public MarkPaidValidator() => RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
}

public class ReasonValidator : AbstractValidator<ReasonRequest>
{
    public ReasonValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}
