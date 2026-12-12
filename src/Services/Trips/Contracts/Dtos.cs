using FluentValidation;
using ShipForMe.Contracts.Marketplace;

namespace ShipForMe.Trips.Contracts;

public record TravelerSummary(Guid UserId, string Name, bool KycVerified, int TrustScore, decimal AverageRating, int RatingCount, int CompletedOrders);

public record TripDto(
    Guid Id, TravelerSummary Traveler,
    string OriginCountry, string OriginCity, string DestinationCountry, string DestinationCity,
    DateTimeOffset DepartureAt, DateTimeOffset? ArrivalAt,
    decimal TotalCapacityKg, decimal AvailableKg, decimal PricePerKg, string Currency,
    string? Notes, string Status, DateTimeOffset CreatedAt);

public record TripRequest(
    string OriginCountry, string OriginCity, string DestinationCountry, string DestinationCity,
    DateTimeOffset DepartureAt, DateTimeOffset? ArrivalAt, decimal CapacityKg, decimal PricePerKg,
    string Currency, string? Notes, bool AcknowledgeProhibitedItems);

public record TripSearchQuery(
    string? OriginCountry, string? DestinationCountry, string? OriginCity, string? DestinationCity,
    DateTimeOffset? From, DateTimeOffset? To, decimal? MinKg, decimal? MaxPricePerKg,
    bool? VerifiedOnly, string? Sort, int? Page, int? PageSize);

public class TripRequestValidator : AbstractValidator<TripRequest>
{
    public TripRequestValidator()
    {
        RuleFor(x => x.OriginCountry).NotEmpty().Matches("^[A-Za-z]{2}$").WithMessage("Use a 2-letter country code.");
        RuleFor(x => x.DestinationCountry).NotEmpty().Matches("^[A-Za-z]{2}$").WithMessage("Use a 2-letter country code.");
        RuleFor(x => x).Must(x => !string.Equals(x.OriginCountry, x.DestinationCountry, StringComparison.OrdinalIgnoreCase))
            .WithName("DestinationCountry").WithMessage("Origin and destination countries must differ.");
        RuleFor(x => x.OriginCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DestinationCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DepartureAt).Must(d => d > DateTimeOffset.UtcNow.AddHours(1)).WithMessage("Departure must be at least one hour from now.")
            .Must(d => d < DateTimeOffset.UtcNow.AddYears(1)).WithMessage("Departure must be within the next year.");
        RuleFor(x => x.ArrivalAt).GreaterThan(x => x.DepartureAt).When(x => x.ArrivalAt.HasValue);
        RuleFor(x => x.CapacityKg).InclusiveBetween(0.5m, 50m);
        RuleFor(x => x.PricePerKg).InclusiveBetween(0.5m, 500m);
        RuleFor(x => x.Currency).Must(c => Currencies.IsSupported(c?.ToUpperInvariant() ?? "")).WithMessage("Unsupported currency.");
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.AcknowledgeProhibitedItems).Equal(true).WithMessage("You must confirm you will not carry prohibited items.");
    }
}
