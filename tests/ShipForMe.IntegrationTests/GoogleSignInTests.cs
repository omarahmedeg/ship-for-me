using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ShipForMe.Identity.Domain;
using ShipForMe.Identity.Services;

namespace ShipForMe.IntegrationTests;

/// <summary>Stands in for Google: the "code" is simply the profile Google would return.</summary>
public sealed class FakeGoogle : IGoogleAuthClient
{
    public static string Code(string subject, string email, bool verified = true, string? hostedDomain = null) =>
        JsonSerializer.Serialize(new GoogleProfile(subject, email, verified, "Google Person", hostedDomain));

    public Task<GoogleProfile> ExchangeAsync(string code, string codeVerifier, string redirectUri, string nonce, CancellationToken ct) =>
        Task.FromResult(JsonSerializer.Deserialize<GoogleProfile>(code)!);
}

[Collection(IdentityCollection.Name)]
public class GoogleSignInTests(IdentityFixture identity)
{
    private const string Password = "Correct-Horse-9";

    private static string NewEmail(string domain = "gmail.com") => $"g-{Guid.NewGuid():N}@{domain}";

    private Task<HttpResponseMessage> GoogleAsync(string code) => identity.Client.PostAsJsonAsync("/auth/google",
        new { code, codeVerifier = new string('v', 43), redirectUri = "http://localhost:3000/api/auth/google/callback", nonce = "n", locale = "en" });

    private Task<HttpResponseMessage> PasswordAsync(string email) =>
        identity.Client.PostAsJsonAsync("/auth/login", new { email, password = Password });

    private async Task RegisterAsync(string email) =>
        (await identity.Client.PostAsJsonAsync("/auth/register", new { email, password = Password, fullName = "Existing User", locale = "en" }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

    private async Task ChangeUserAsync(string email, Func<UserManager<AppUser>, AppUser, Task> change)
    {
        using var scope = identity.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        await change(users, (await users.FindByEmailAsync(email))!);
    }

    private static async Task<JsonNode> BodyAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(expected, text);
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task First_sign_in_creates_a_confirmed_account_and_the_next_one_reuses_it()
    {
        var (subject, email) = (Guid.NewGuid().ToString("N"), NewEmail());

        var first = await BodyAsync(await GoogleAsync(FakeGoogle.Code(subject, email)));
        var second = await BodyAsync(await GoogleAsync(FakeGoogle.Code(subject, NewEmail()))); // the Google address may change

        first["user"]!["email"]!.GetValue<string>().ShouldBe(email);
        first["user"]!["emailConfirmed"]!.GetValue<bool>().ShouldBeTrue();
        second["user"]!["id"]!.GetValue<string>().ShouldBe(first["user"]!["id"]!.GetValue<string>());

        var me = new HttpRequestMessage(HttpMethod.Get, "/account/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", first["accessToken"]!.GetValue<string>());
        (await identity.Client.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Linking_a_confirmed_account_keeps_its_password()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        await ChangeUserAsync(email, async (users, user) => { user.EmailConfirmed = true; await users.UpdateAsync(user); });

        await BodyAsync(await GoogleAsync(FakeGoogle.Code(Guid.NewGuid().ToString("N"), email)));

        (await PasswordAsync(email)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Linking_an_unconfirmed_account_removes_the_password_and_sessions_set_by_whoever_made_it()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var stranger = await BodyAsync(await PasswordAsync(email));

        await BodyAsync(await GoogleAsync(FakeGoogle.Code(Guid.NewGuid().ToString("N"), email)));

        (await PasswordAsync(email)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await identity.Client.PostAsJsonAsync("/auth/refresh", new { refreshToken = stranger["refreshToken"]!.GetValue<string>() }))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_address_google_does_not_host_cannot_open_an_existing_account()
    {
        var email = NewEmail("example.com");
        await RegisterAsync(email);

        var body = await BodyAsync(await GoogleAsync(FakeGoogle.Code(Guid.NewGuid().ToString("N"), email)), HttpStatusCode.Conflict);

        body["code"]!.GetValue<string>().ShouldBe("google_link_required");
    }

    [Fact]
    public async Task An_unverified_google_address_is_refused()
    {
        var body = await BodyAsync(await GoogleAsync(FakeGoogle.Code(Guid.NewGuid().ToString("N"), NewEmail(), verified: false)), HttpStatusCode.Forbidden);
        body["code"]!.GetValue<string>().ShouldBe("google_email_unverified");
    }

    [Fact]
    public async Task A_blocked_user_cannot_get_in_through_google()
    {
        var (subject, email) = (Guid.NewGuid().ToString("N"), NewEmail());
        await BodyAsync(await GoogleAsync(FakeGoogle.Code(subject, email)));
        await ChangeUserAsync(email, async (users, user) => { user.IsBlocked = true; await users.UpdateAsync(user); });

        (await GoogleAsync(FakeGoogle.Code(subject, email))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Two_factor_is_still_required()
    {
        var (subject, email) = (Guid.NewGuid().ToString("N"), NewEmail());
        await BodyAsync(await GoogleAsync(FakeGoogle.Code(subject, email)));
        var recovery = "";
        await ChangeUserAsync(email, async (users, user) =>
        {
            await users.ResetAuthenticatorKeyAsync(user);
            await users.SetTwoFactorEnabledAsync(user, true);
            recovery = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 1))!.Single();
        });

        var pending = await BodyAsync(await GoogleAsync(FakeGoogle.Code(subject, email)));
        pending["requiresTwoFactor"]!.GetValue<bool>().ShouldBeTrue();
        pending["accessToken"].ShouldBeNull();
        var ticket = pending["twoFactorTicket"]!.GetValue<string>();

        Task<HttpResponseMessage> Finish(string t, string code) =>
            identity.Client.PostAsJsonAsync("/auth/google/two-factor", new { ticket = t, recoveryCode = code });

        (await Finish(ticket, "wrong-code")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Finish("forged", recovery)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BodyAsync(await Finish(ticket, recovery)))["accessToken"]!.GetValue<string>().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Readiness_does_not_open_a_new_broker_connection_per_probe()
    {
        for (var i = 0; i < 10; i++) (await identity.Client.GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await identity.CountBrokerConnectionsAsync()).ShouldBeLessThan(5);
    }
}
