using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Contracts.Marketplace;

namespace ShipForMe.Trips.Domain;

public class Trip : Entity
{
    public Guid TravelerId { get; private set; }
    public string OriginCountry { get; private set; } = "";
    public string OriginCity { get; private set; } = "";
    public string DestinationCountry { get; private set; } = "";
    public string DestinationCity { get; private set; } = "";
    public DateTimeOffset DepartureAt { get; private set; }
    public DateTimeOffset? ArrivalAt { get; private set; }
    public decimal TotalCapacityKg { get; private set; }
    public decimal AvailableKg { get; private set; }
    public decimal PricePerKg { get; private set; }
    public string Currency { get; private set; } = "USD";
    public string? Notes { get; private set; }
    public DateTimeOffset ProhibitedItemsAcknowledgedAt { get; private set; }
    public string Status { get; private set; } = TripStatuses.Active;

    /// <summary>PostgreSQL xmin: optimistic concurrency so two orders cannot over-reserve the same kilos.</summary>
    public uint Version { get; private set; }

    private Trip() { }

    public static Trip Create(
        Guid travelerId, string originCountry, string originCity, string destinationCountry, string destinationCity,
        DateTimeOffset departureAt, DateTimeOffset? arrivalAt, decimal capacityKg, decimal pricePerKg, string currency,
        string? notes, DateTimeOffset now)
    {
        var trip = new Trip
        {
            TravelerId = travelerId,
            TotalCapacityKg = capacityKg,
            AvailableKg = capacityKg,
            ProhibitedItemsAcknowledgedAt = now
        };
        trip.ApplyDetails(originCountry, originCity, destinationCountry, destinationCity, departureAt, arrivalAt, pricePerKg, currency, notes);
        return trip;
    }

    public decimal ReservedKg => TotalCapacityKg - AvailableKg;

    public void Update(
        string originCountry, string originCity, string destinationCountry, string destinationCity,
        DateTimeOffset departureAt, DateTimeOffset? arrivalAt, decimal capacityKg, decimal pricePerKg, string currency, string? notes)
    {
        if (Status is not (TripStatuses.Active or TripStatuses.Full))
            throw AppException.Conflict("trip_not_editable", "Only active trips can be edited.");
        if (capacityKg < ReservedKg)
            throw AppException.Conflict("capacity_below_reserved", $"{ReservedKg:0.##} kg is already reserved by orders.");
        if (ReservedKg > 0 && (originCountry != OriginCountry || destinationCountry != DestinationCountry || currency != Currency))
            throw AppException.Conflict("trip_has_orders", "Route and currency cannot change once orders exist.");

        ApplyDetails(originCountry, originCity, destinationCountry, destinationCity, departureAt, arrivalAt, pricePerKg, currency, notes);
        var delta = capacityKg - TotalCapacityKg;
        TotalCapacityKg = capacityKg;
        AvailableKg += delta;
        RefreshAvailabilityStatus();
        Touch();
    }

    public void Cancel()
    {
        if (Status is TripStatuses.Cancelled or TripStatuses.Completed or TripStatuses.Expired)
            throw AppException.Conflict("trip_closed", "This trip is already closed.");
        if (ReservedKg > 0)
            throw AppException.Conflict("trip_has_orders", "This trip has active orders. Resolve them before cancelling.");
        Status = TripStatuses.Cancelled;
        Touch();
    }

    public void Expire()
    {
        if (Status is TripStatuses.Active or TripStatuses.Full)
        {
            Status = ReservedKg > 0 ? TripStatuses.Completed : TripStatuses.Expired;
            Touch();
        }
    }

    /// <summary>Reserves kilos for an order. Returns false (without changing state) when capacity is unavailable.</summary>
    public bool TryReserve(decimal kg, DateTimeOffset now, out string? failure)
    {
        failure = null;
        if (Status != TripStatuses.Active) { failure = "The trip is no longer accepting orders."; return false; }
        if (DepartureAt <= now) { failure = "The trip has already departed."; return false; }
        if (kg > AvailableKg) { failure = "Not enough capacity remains on this trip."; return false; }

        AvailableKg -= kg;
        RefreshAvailabilityStatus();
        Touch();
        return true;
    }

    public void Release(decimal kg)
    {
        AvailableKg = Math.Min(TotalCapacityKg, AvailableKg + kg);
        RefreshAvailabilityStatus();
        Touch();
    }

    private void RefreshAvailabilityStatus()
    {
        if (Status == TripStatuses.Active && AvailableKg <= 0) Status = TripStatuses.Full;
        else if (Status == TripStatuses.Full && AvailableKg > 0) Status = TripStatuses.Active;
    }

    private void ApplyDetails(
        string originCountry, string originCity, string destinationCountry, string destinationCity,
        DateTimeOffset departureAt, DateTimeOffset? arrivalAt, decimal pricePerKg, string currency, string? notes)
    {
        OriginCountry = originCountry.ToUpperInvariant();
        OriginCity = originCity.Trim();
        DestinationCountry = destinationCountry.ToUpperInvariant();
        DestinationCity = destinationCity.Trim();
        DepartureAt = departureAt;
        ArrivalAt = arrivalAt;
        PricePerKg = pricePerKg;
        Currency = currency.ToUpperInvariant();
        Notes = notes?.Trim();
    }

    public TripUpserted ToEvent() => new(
        Id, TravelerId, OriginCountry, OriginCity, DestinationCountry, DestinationCity, DepartureAt, ArrivalAt,
        AvailableKg, PricePerKg, Currency, Status, UpdatedAt);
}

public class CapacityReservation
{
    public Guid OrderId { get; set; }
    public Guid TripId { get; set; }
    public decimal Kg { get; set; }
    public bool Released { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Local read model of the people who post trips: identity display, reputation and eligibility.</summary>
public class TravelerInfo
{
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
    public bool KycVerified { get; set; }
    public int TrustScore { get; set; }
    public decimal AverageRating { get; set; }
    public int RatingCount { get; set; }
    public int CompletedOrders { get; set; }
    public bool IsBlocked { get; set; }

    /// <summary>"Omar Hassan" becomes "Omar H." so listings never expose full names publicly.</summary>
    public static string ToDisplayName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => "Member",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}."
        };
    }
}
