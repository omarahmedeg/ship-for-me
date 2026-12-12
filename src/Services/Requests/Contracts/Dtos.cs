using FluentValidation;
using ShipForMe.Contracts.Marketplace;

namespace ShipForMe.Requests.Contracts;

public record RequesterSummary(Guid UserId, string Name, bool KycVerified, int TrustScore, decimal AverageRating, int RatingCount, int CompletedOrders);

public record RequestDto(
    Guid Id, RequesterSummary Requester, string Title, string? Description, string Category,
    string OriginCountry, string OriginCity, string DestinationCountry, string DestinationCity,
    string? ItemUrl, decimal ItemPrice, decimal WeightKg, decimal OfferedReward, string Currency,
    DateTimeOffset? NeededBy, Guid[] ImageFileIds, string Status, DateTimeOffset CreatedAt);

public record RequestBody(
    string Title, string? Description, string Category,
    string OriginCountry, string OriginCity, string DestinationCountry, string DestinationCity,
    string? ItemUrl, decimal ItemPrice, decimal WeightKg, decimal OfferedReward, string Currency,
    DateTimeOffset? NeededBy, Guid[]? ImageFileIds);

public record RequestSearchQuery(
    string? OriginCountry, string? DestinationCountry, string? OriginCity, string? DestinationCity,
    string? Category, decimal? MaxWeightKg, decimal? MinReward, string? Q, string? Sort, int? Page, int? PageSize);

public class RequestBodyValidator : AbstractValidator<RequestBody>
{
    public RequestBodyValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(5).MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Category).Must(c => ItemCategories.Allowed.Contains(c?.ToLowerInvariant() ?? "")).WithMessage("Unknown category.");
        RuleFor(x => x.OriginCountry).NotEmpty().Matches("^[A-Za-z]{2}$");
        RuleFor(x => x.DestinationCountry).NotEmpty().Matches("^[A-Za-z]{2}$");
        RuleFor(x => x).Must(x => !string.Equals(x.OriginCountry, x.DestinationCountry, StringComparison.OrdinalIgnoreCase))
            .WithName("DestinationCountry").WithMessage("Origin and destination countries must differ.");
        RuleFor(x => x.OriginCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DestinationCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ItemUrl).Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .When(x => !string.IsNullOrWhiteSpace(x.ItemUrl)).WithMessage("Item link must be a valid http(s) URL.")
            .MaximumLength(500);
        RuleFor(x => x.ItemPrice).InclusiveBetween(0m, 10_000m);
        RuleFor(x => x.WeightKg).InclusiveBetween(0.05m, 30m);
        RuleFor(x => x.OfferedReward).InclusiveBetween(1m, 5_000m);
        RuleFor(x => x.Currency).Must(c => Currencies.IsSupported(c?.ToUpperInvariant() ?? "")).WithMessage("Unsupported currency.");
        RuleFor(x => x.NeededBy).Must(d => d > DateTimeOffset.UtcNow.AddDays(1)).When(x => x.NeededBy.HasValue)
            .WithMessage("Needed-by date must be at least a day from now.");
        RuleFor(x => x.ImageFileIds).Must(i => i is null || i.Length <= 5).WithMessage("At most 5 images.");
    }
}
