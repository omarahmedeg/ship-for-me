using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Trips.Domain;

namespace ShipForMe.UnitTests.Trips;

public class TripTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private static Trip NewTrip(decimal kg = 10m) =>
        Trip.Create(Guid.NewGuid(), "us", "New York ", "eg", " Cairo", T0.AddDays(7), null, kg, 12m, "usd", " notes ", T0);

    [Fact]
    public void Create_normalises_codes_and_text()
    {
        var t = NewTrip();
        t.OriginCountry.ShouldBe("US");
        t.DestinationCountry.ShouldBe("EG");
        t.Currency.ShouldBe("USD");
        t.OriginCity.ShouldBe("New York");
        t.DestinationCity.ShouldBe("Cairo");
        t.Notes.ShouldBe("notes");
        t.AvailableKg.ShouldBe(10m);
        t.Status.ShouldBe(TripStatuses.Active);
    }

    [Fact]
    public void Reserving_reduces_capacity_and_fills_the_trip()
    {
        var t = NewTrip(5m);
        t.TryReserve(3m, T0, out _).ShouldBeTrue();
        t.AvailableKg.ShouldBe(2m);
        t.TryReserve(2m, T0, out _).ShouldBeTrue();
        t.Status.ShouldBe(TripStatuses.Full);
    }

    [Fact]
    public void Reserving_more_than_available_fails_without_changing_state()
    {
        var t = NewTrip(5m);
        t.TryReserve(6m, T0, out var why).ShouldBeFalse();
        why.ShouldNotBeNull();
        t.AvailableKg.ShouldBe(5m);
    }

    [Fact]
    public void Cannot_reserve_on_a_departed_trip()
    {
        NewTrip().TryReserve(1m, T0.AddDays(8), out _).ShouldBeFalse();
    }

    [Fact]
    public void Releasing_reopens_a_full_trip_and_never_exceeds_total()
    {
        var t = NewTrip(5m);
        t.TryReserve(5m, T0, out _);
        t.Release(2m);
        t.Status.ShouldBe(TripStatuses.Active);
        t.Release(100m);
        t.AvailableKg.ShouldBe(5m);
    }

    [Fact]
    public void Trip_with_reservations_cannot_be_cancelled_or_shrunk_below_reserved()
    {
        var t = NewTrip(10m);
        t.TryReserve(4m, T0, out _);
        Should.Throw<AppException>(() => t.Cancel()).Code.ShouldBe("trip_has_orders");
        Should.Throw<AppException>(() => t.Update("US", "NYC", "EG", "Cairo", T0.AddDays(7), null, 3m, 12m, "USD", null))
            .Code.ShouldBe("capacity_below_reserved");
    }

    [Fact]
    public void Route_and_currency_are_locked_once_orders_exist()
    {
        var t = NewTrip(10m);
        t.TryReserve(4m, T0, out _);
        Should.Throw<AppException>(() => t.Update("US", "NYC", "AE", "Dubai", T0.AddDays(7), null, 10m, 12m, "USD", null))
            .Code.ShouldBe("trip_has_orders");
    }

    [Fact]
    public void Increasing_capacity_adds_to_the_available_kilos()
    {
        var t = NewTrip(10m);
        t.TryReserve(4m, T0, out _);
        t.Update("US", "New York", "EG", "Cairo", T0.AddDays(7), null, 15m, 12m, "USD", null);
        t.AvailableKg.ShouldBe(11m);
    }

    [Fact]
    public void Expiry_marks_unused_trips_expired_and_used_trips_completed()
    {
        var unused = NewTrip();
        unused.Expire();
        unused.Status.ShouldBe(TripStatuses.Expired);

        var used = NewTrip();
        used.TryReserve(1m, T0, out _);
        used.Expire();
        used.Status.ShouldBe(TripStatuses.Completed);
    }

    [Fact]
    public void Display_name_hides_the_family_name()
    {
        TravelerInfo.ToDisplayName("Omar Ali Hassan").ShouldNotContain("Hassan");
        TravelerInfo.ToDisplayName("Omar Ali Hassan").ShouldStartWith("Omar");
    }
}
