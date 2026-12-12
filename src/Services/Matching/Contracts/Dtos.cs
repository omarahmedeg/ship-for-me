using FluentValidation;

namespace ShipForMe.Matching.Contracts;

public record CreateOfferRequest(Guid TripId, Guid RequestId, decimal Reward, string? Message);
public record CounterOfferRequest(decimal Reward, string? Message);

public record OfferTripInfo(Guid TripId, string OriginCountry, string OriginCity, string DestinationCountry, string DestinationCity, DateTimeOffset DepartureAt, decimal PricePerKg);
public record OfferRequestInfo(Guid RequestId, string Title, decimal WeightKg, decimal ItemPrice, decimal OfferedReward);
public record RevisionDto(int Number, Guid ProposedBy, decimal Reward, string? Message, DateTimeOffset At);

public record OfferDto(
    Guid Id, OfferTripInfo? Trip, OfferRequestInfo? Request, Guid TravelerId, Guid RequesterId,
    decimal Reward, string Currency, Guid ProposedBy, string Status, string? Message,
    DateTimeOffset ExpiresAt, int RevisionCount, bool YourTurn, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public record MatchDto(Guid TripId, Guid RequestId, int Score, int Route, int Capacity, int Date, int Price, int Trust, decimal SuggestedReward);

public class CreateOfferValidator : AbstractValidator<CreateOfferRequest>
{
    public CreateOfferValidator()
    {
        RuleFor(x => x.TripId).NotEmpty();
        RuleFor(x => x.RequestId).NotEmpty();
        RuleFor(x => x.Reward).InclusiveBetween(1m, 5_000m);
        RuleFor(x => x.Message).MaximumLength(500);
    }
}

public class CounterOfferValidator : AbstractValidator<CounterOfferRequest>
{
    public CounterOfferValidator()
    {
        RuleFor(x => x.Reward).InclusiveBetween(1m, 5_000m);
        RuleFor(x => x.Message).MaximumLength(500);
    }
}
