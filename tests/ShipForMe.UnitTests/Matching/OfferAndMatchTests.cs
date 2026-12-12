using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Matching.Domain;

namespace ShipForMe.UnitTests.Matching;

public class OfferTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _traveler = Guid.NewGuid();
    private readonly Guid _requester = Guid.NewGuid();

    private Offer NewOffer(Guid? proposedBy = null) =>
        Offer.Create(Guid.NewGuid(), Guid.NewGuid(), _traveler, _requester, proposedBy ?? _traveler, 20m, "USD", "  hello ", T0);

    [Fact]
    public void New_offer_is_pending_with_first_revision_and_48h_lifetime()
    {
        var o = NewOffer();
        o.Status.ShouldBe(OfferStatus.Pending);
        o.RevisionCount.ShouldBe(1);
        o.Revisions.Count.ShouldBe(1);
        o.Message.ShouldBe("hello");
        o.ExpiresAt.ShouldBe(T0.AddHours(48));
    }

    [Fact]
    public void Only_the_other_side_can_accept()
    {
        var o = NewOffer(_traveler);
        Should.Throw<AppException>(() => o.Accept(_traveler, T0)).Code.ShouldBe("not_your_turn");
        o.Accept(_requester, T0);
        o.Status.ShouldBe(OfferStatus.Accepted);
    }

    [Fact]
    public void Strangers_cannot_respond()
    {
        var o = NewOffer();
        Should.Throw<AppException>(() => o.Accept(Guid.NewGuid(), T0)).StatusCode.ShouldBe(403);
    }

    [Fact]
    public void Counter_flips_the_turn_and_extends_the_deadline()
    {
        var o = NewOffer(_traveler);
        o.Counter(_requester, 15m, null, T0.AddHours(10));
        o.Reward.ShouldBe(15m);
        o.ProposedBy.ShouldBe(_requester);
        o.RevisionCount.ShouldBe(2);
        o.ExpiresAt.ShouldBe(T0.AddHours(58));
        Should.Throw<AppException>(() => o.Counter(_requester, 14m, null, T0.AddHours(11))).Code.ShouldBe("not_your_turn");
    }

    [Fact]
    public void Negotiation_is_capped()
    {
        var o = NewOffer(_traveler);
        var turn = _requester;
        for (var i = 1; i < Offer.MaxRevisions; i++)
        {
            o.Counter(turn, 10m + i, null, T0);
            turn = turn == _requester ? _traveler : _requester;
        }
        o.RevisionCount.ShouldBe(Offer.MaxRevisions);
        Should.Throw<AppException>(() => o.Counter(turn, 99m, null, T0)).Code.ShouldBe("negotiation_limit");
    }

    [Fact]
    public void Expired_offers_cannot_be_answered()
    {
        var o = NewOffer(_traveler);
        Should.Throw<AppException>(() => o.Accept(_requester, T0.AddHours(49))).Code.ShouldBe("offer_expired");
    }

    [Fact]
    public void Closed_offers_cannot_be_answered_again()
    {
        var o = NewOffer(_traveler);
        o.Reject(_requester, T0);
        Should.Throw<AppException>(() => o.Accept(_requester, T0)).Code.ShouldBe("offer_closed");
    }

    [Fact]
    public void Only_the_proposer_can_withdraw()
    {
        var o = NewOffer(_traveler);
        Should.Throw<AppException>(() => o.Withdraw(_requester)).StatusCode.ShouldBe(403);
        o.Withdraw(_traveler);
        o.Status.ShouldBe(OfferStatus.Withdrawn);
    }

    [Fact]
    public void Expire_and_supersede_only_touch_pending_offers()
    {
        var accepted = NewOffer(_traveler);
        accepted.Accept(_requester, T0);
        accepted.Expire();
        accepted.Supersede();
        accepted.Status.ShouldBe(OfferStatus.Accepted);

        var pending = NewOffer();
        pending.Supersede();
        pending.Status.ShouldBe(OfferStatus.Superseded);
    }
}

public class MatchScorerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private static TripSnapshot Trip(Action<TripSnapshot>? edit = null)
    {
        var t = new TripSnapshot
        {
            TripId = Guid.NewGuid(), TravelerId = Guid.NewGuid(), OriginCountry = "US", OriginCity = "New York",
            DestinationCountry = "EG", DestinationCity = "Cairo", DepartureAt = T0.AddDays(5), AvailableKg = 10,
            PricePerKg = 10, Currency = "USD", Status = "active"
        };
        edit?.Invoke(t);
        return t;
    }

    private static RequestSnapshot Request(Action<RequestSnapshot>? edit = null)
    {
        var r = new RequestSnapshot
        {
            RequestId = Guid.NewGuid(), RequesterId = Guid.NewGuid(), OriginCountry = "us", OriginCity = "new york",
            DestinationCountry = "eg", DestinationCity = "Cairo", WeightKg = 2, ItemPrice = 100, OfferedReward = 20,
            Currency = "USD", NeededBy = T0.AddDays(10), Status = "open"
        };
        edit?.Invoke(r);
        return r;
    }

    [Fact]
    public void Perfect_match_scores_high_and_components_add_up()
    {
        var s = MatchScorer.Score(Trip(), Request(), travelerTrust: 100)!;
        s.Route.ShouldBe(20);
        s.Capacity.ShouldBe(10);
        s.Date.ShouldBe(25);
        s.Price.ShouldBe(25);
        s.Trust.ShouldBe(20);
        s.Total.ShouldBe(100);
    }

    [Fact]
    public void Different_corridor_or_currency_never_match()
    {
        MatchScorer.Score(Trip(t => t.DestinationCountry = "AE"), Request(), 50).ShouldBeNull();
        MatchScorer.Score(Trip(t => t.OriginCountry = "GB"), Request(), 50).ShouldBeNull();
        MatchScorer.Score(Trip(t => t.Currency = "EUR"), Request(), 50).ShouldBeNull();
    }

    [Fact]
    public void Not_enough_capacity_does_not_match()
    {
        MatchScorer.Score(Trip(t => t.AvailableKg = 1), Request(), 50).ShouldBeNull();
    }

    [Fact]
    public void Late_departure_scores_lower_than_on_time()
    {
        var onTime = MatchScorer.Score(Trip(), Request(), 50)!;
        var late = MatchScorer.Score(Trip(t => t.DepartureAt = T0.AddDays(12)), Request(), 50)!;
        var tooLate = MatchScorer.Score(Trip(t => t.DepartureAt = T0.AddDays(30)), Request(), 50)!;
        onTime.Date.ShouldBeGreaterThan(late.Date);
        late.Date.ShouldBeGreaterThan(tooLate.Date);
        tooLate.Date.ShouldBe(0);
    }

    [Fact]
    public void Low_reward_reduces_the_price_score_proportionally()
    {
        var s = MatchScorer.Score(Trip(), Request(r => r.OfferedReward = 10), 50)!; // suggested is 20
        s.Price.ShouldBe(12); // 25 * 0.5 = 12.5, banker's rounding
    }

    [Fact]
    public void Trust_is_clamped()
    {
        MatchScorer.Score(Trip(), Request(), 500)!.Trust.ShouldBe(20);
        MatchScorer.Score(Trip(), Request(), -5)!.Trust.ShouldBe(0);
    }

    [Fact]
    public void Suggested_reward_is_price_per_kg_times_weight()
    {
        MatchScorer.SuggestedReward(Trip(), Request()).ShouldBe(20m);
    }
}
