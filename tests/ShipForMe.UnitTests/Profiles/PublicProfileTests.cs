using ShipForMe.Profiles.Services;

namespace ShipForMe.UnitTests.Profiles;

public class PublicProfileTests
{
    [Theory]
    [InlineData("Omar Ahmed Hassan", "Omar H.")]
    [InlineData("Omar Hassan", "Omar H.")]
    [InlineData("Omar", "Omar")]
    [InlineData("  ", "Member")]
    [InlineData("", "Member")]
    public void Public_profiles_only_show_first_name_and_last_initial(string full, string expected)
    {
        ProfileService.ShortName(full).ShouldBe(expected);
    }
}
