namespace ShipForMe.Contracts.Marketplace;

public static class TripStatuses
{
    public const string Active = "Active";
    public const string Full = "Full";
    public const string Cancelled = "Cancelled";
    public const string Completed = "Completed";
    public const string Expired = "Expired";
}

public static class RequestStatuses
{
    public const string Open = "Open";
    public const string Matched = "Matched";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
}

public static class Currencies
{
    public static readonly string[] Supported = ["USD", "EUR", "GBP", "EGP", "SAR", "AED"];
    public static bool IsSupported(string currency) => Supported.Contains(currency);
}

public static class ItemCategories
{
    /// <summary>Categories requesters can pick. Prohibited categories are rejected at request time.</summary>
    public static readonly string[] Allowed =
        ["electronics", "clothing", "cosmetics", "books", "toys", "documents", "sports", "home", "baby", "other"];

    /// <summary>Items that must never be carried on behalf of strangers (law, airline rules and platform policy).</summary>
    public static readonly string[] ProhibitedKeywords =
    [
        "weapon", "gun", "firearm", "ammunition", "explosive", "drug", "narcotic", "cannabis", "marijuana",
        "cash", "currency notes", "counterfeit", "fake", "stolen", "lithium battery bulk", "flammable", "fireworks",
        "alcohol", "tobacco bulk", "medicine prescription", "prescription drugs", "pork", "perishable", "live animal"
    ];
}

/// <summary>Full snapshot of a trip. Consumers upsert their local read model.</summary>
public record TripUpserted(
    Guid TripId, Guid TravelerId,
    string OriginCountry, string OriginCity,
    string DestinationCountry, string DestinationCity,
    DateTimeOffset DepartureAt, DateTimeOffset? ArrivalAt,
    decimal AvailableKg, decimal PricePerKg, string Currency,
    string Status, DateTimeOffset UpdatedAt);

/// <summary>Full snapshot of a delivery request.</summary>
public record RequestUpserted(
    Guid RequestId, Guid RequesterId, string Title,
    string OriginCountry, string OriginCity,
    string DestinationCountry, string DestinationCity,
    decimal WeightKg, decimal ItemPrice, decimal OfferedReward, string Currency,
    DateTimeOffset? NeededBy, string Status, DateTimeOffset UpdatedAt);

public record OfferCreated(
    Guid OfferId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    Guid ProposedBy, decimal Reward, string Currency, string? Message);

public record OfferCountered(
    Guid OfferId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    Guid ProposedBy, decimal Reward, string Currency, string? Message);

public record OfferAccepted(
    Guid OfferId, Guid TripId, Guid RequestId, Guid TravelerId, Guid RequesterId,
    decimal Reward, decimal ItemPrice, decimal WeightKg, string Currency, DateTimeOffset At);

public record OfferRejected(Guid OfferId, Guid TravelerId, Guid RequesterId, Guid RejectedBy);

public record OfferExpired(Guid OfferId, Guid TravelerId, Guid RequesterId);
