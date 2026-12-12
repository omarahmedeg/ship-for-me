using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ShipForMe.IntegrationTests;

[Collection(IdentityCollection.Name)]
public class RefreshTokenTests(IdentityFixture identity)
{
    private const string Password = "Correct-Horse-9";

    private sealed record Tokens(string AccessToken, string RefreshToken);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<Tokens> RegisterAsync()
    {
        var client = identity.Client;
        var email = $"it-{Guid.NewGuid():N}@example.com";
        var reg = await client.PostAsJsonAsync("/auth/register", new { email, password = Password, fullName = "Integration Tester", locale = "en" });
        reg.StatusCode.ShouldBe(HttpStatusCode.Created, await reg.Content.ReadAsStringAsync());

        var login = await client.PostAsJsonAsync("/auth/login", new { email, password = Password });
        login.StatusCode.ShouldBe(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        return (await login.Content.ReadFromJsonAsync<Tokens>(Json))!;
    }

    private Task<HttpResponseMessage> RefreshAsync(string token) =>
        identity.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = token });

    [Fact]
    public async Task Access_token_says_whether_two_factor_was_used()
    {
        var tokens = await RegisterAsync();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.AccessToken);
        jwt.Claims.Single(c => c.Type == "tfa").Value.ShouldBe("0");
    }

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var first = await RegisterAsync();

        var response = await RefreshAsync(first.RefreshToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = (await response.Content.ReadFromJsonAsync<Tokens>(Json))!;

        second.RefreshToken.ShouldNotBe(first.RefreshToken);
        second.AccessToken.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Two_tabs_refreshing_at_the_same_time_both_succeed_and_get_the_same_session()
    {
        var first = await RegisterAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => RefreshAsync(first.RefreshToken)));

        results.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        var tokens = await Task.WhenAll(results.Select(r => r.Content.ReadFromJsonAsync<Tokens>(Json)));
        tokens.Select(t => t!.RefreshToken).Distinct().Count().ShouldBe(1, "a replayed refresh must hand back the same rotated token");

        // ...and that rotated token is real and usable.
        (await RefreshAsync(tokens[0]!.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Reusing_an_old_token_after_the_grace_window_revokes_the_whole_family()
    {
        var first = await RegisterAsync();
        var rotated = (await (await RefreshAsync(first.RefreshToken)).Content.ReadFromJsonAsync<Tokens>(Json))!;

        await Task.Delay(TimeSpan.FromSeconds(12)); // longer than the 10 s reuse grace

        (await RefreshAsync(first.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        // A stolen-token scenario: the legitimate descendant is revoked too.
        (await RefreshAsync(rotated.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
