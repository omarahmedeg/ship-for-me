namespace ShipForMe.Matching.Domain;

/// <summary>Local copy of a trip, kept current from TripUpserted events.</summary>
public class TripSnapshot
{
    public Guid TripId { get; set; }
    public Guid TravelerId { get; set; }
    public string OriginCountry { get; set; } = "";
    public string OriginCity { get; set; } = "";
    public string DestinationCountry { get; set; } = "";
    public string DestinationCity { get; set; } = "";
    public DateTimeOffset DepartureAt { get; set; }
    public decimal AvailableKg { get; set; }
    public decimal PricePerKg { get; set; }
    public string Currency { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Local copy of a delivery request, kept current from RequestUpserted events.</summary>
public class RequestSnapshot
{
    public Guid RequestId { get; set; }
    public Guid RequesterId { get; set; }
    public string Title { get; set; } = "";
    public string OriginCountry { get; set; } = "";
    public string OriginCity { get; set; } = "";
    public string DestinationCountry { get; set; } = "";
    public string DestinationCity { get; set; } = "";
    public decimal WeightKg { get; set; }
    public decimal ItemPrice { get; set; }
    public decimal OfferedReward { get; set; }
    public string Currency { get; set; } = "";
    public DateTimeOffset? NeededBy { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

public class UserTrust
{
    public Guid UserId { get; set; }
    public int TrustScore { get; set; }
    public bool KycVerified { get; set; }
    public bool IsBlocked { get; set; }
}

public class UserBlockEdge
{
    public Guid UserId { get; set; }
    public Guid OtherUserId { get; set; }
}

public record MatchScore(int Total, int Route, int Capacity, int Date, int Price, int Trust);

/// <summary>
/// Scores how well a trip fits a request (0..100). Returns null when they cannot match at all
/// (different corridor, currency or not enough capacity). Pure function, easy to unit test.
/// </summary>
public static class MatchScorer
{
    public static MatchScore? Score(TripSnapshot trip, RequestSnapshot request, int travelerTrust)
    {
        if (!string.Equals(trip.OriginCountry, request.OriginCountry, StringComparison.OrdinalIgnoreCase)) return null;
        if (!string.Equals(trip.DestinationCountry, request.DestinationCountry, StringComparison.OrdinalIgnoreCase)) return null;
        if (!string.Equals(trip.Currency, request.Currency, StringComparison.OrdinalIgnoreCase)) return null;
        if (trip.AvailableKg < request.WeightKg) return null;

        // Same country pair is a given; matching cities is the strong signal.
        var route = 0;
        if (string.Equals(trip.OriginCity, request.OriginCity, StringComparison.OrdinalIgnoreCase)) route += 10;
        if (string.Equals(trip.DestinationCity, request.DestinationCity, StringComparison.OrdinalIgnoreCase)) route += 10;

        var capacity = trip.AvailableKg >= request.WeightKg * 1.5m ? 10 : 6;

        var date = request.NeededBy is not { } needed ? 15
            : trip.DepartureAt <= needed ? 25
            : trip.DepartureAt <= needed.AddDays(3) ? 10
            : 0;

        var suggested = trip.PricePerKg * request.WeightKg;
        var price = suggested <= 0 ? 25 : (int)Math.Round(25m * Math.Min(1m, request.OfferedReward / suggested));

        var trust = (int)Math.Round(Math.Clamp(travelerTrust, 0, 100) / 100.0 * 20);

        return new MatchScore(route + capacity + date + price + trust, route, capacity, date, price, trust);
    }

    public static decimal SuggestedReward(TripSnapshot trip, RequestSnapshot request) =>
        Math.Round(trip.PricePerKg * request.WeightKg, 2);
}
