using ShipForMe.Profiles.Domain;
using ShipForMe.Requests.Domain;

namespace ShipForMe.UnitTests.Profiles;

public class TrustScoreTests
{
    [Fact]
    public void New_unverified_user_starts_at_the_base_score()
    {
        TrustScoreCalculator.Calculate(false, 0, 0, 0, 0, 0).ShouldBe(TrustScoreCalculator.BaseScore);
    }

    [Fact]
    public void Verification_adds_thirty_points()
    {
        TrustScoreCalculator.Calculate(true, 0, 0, 0, 0, 0).ShouldBe(50);
    }

    [Fact]
    public void Ratings_count_proportionally_until_five_reviews()
    {
        var one = TrustScoreCalculator.Calculate(false, 5m, 1, 0, 0, 0);
        var five = TrustScoreCalculator.Calculate(false, 5m, 5, 0, 0, 0);
        one.ShouldBeLessThan(five);
        five.ShouldBe(50);
    }

    [Fact]
    public void Completed_orders_and_age_are_capped()
    {
        TrustScoreCalculator.Calculate(false, 0, 0, 1000, 0, 100000).ShouldBe(40);
    }

    [Fact]
    public void Lost_disputes_hurt_and_score_is_clamped()
    {
        TrustScoreCalculator.Calculate(true, 5m, 20, 20, 0, 365).ShouldBeLessThanOrEqualTo(100);
        TrustScoreCalculator.Calculate(false, 0, 0, 0, 10, 0).ShouldBe(0);
        TrustScoreCalculator.Calculate(true, 5m, 10, 10, 1, 365).ShouldBeLessThan(TrustScoreCalculator.Calculate(true, 5m, 10, 10, 0, 365));
    }
}

public class ProhibitedItemsTests
{
    [Theory]
    [InlineData("I need a gun delivered")]
    [InlineData("Stolen phone")]
    [InlineData("a box of FIREWORKS!")]
    public void Flags_prohibited_keywords(string text)
    {
        ProhibitedItems.Find(text).ShouldNotBeNull();
    }

    [Fact]
    public void Does_not_flag_words_that_merely_contain_a_keyword()
    {
        // "gun" is inside "Gunnar" and "begun"; they are different words.
        ProhibitedItems.Find("Gunnar has begun reading").ShouldBeNull();
    }

    [Fact]
    public void Checks_every_text_field()
    {
        ProhibitedItems.Find("harmless title", null, "a gun").ShouldNotBeNull();
        ProhibitedItems.Find("running shoes", "size 42").ShouldBeNull();
    }
}
