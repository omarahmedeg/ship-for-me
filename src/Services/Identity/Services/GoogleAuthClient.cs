using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ShipForMe.BuildingBlocks.Common;

namespace ShipForMe.Identity.Services;

public sealed class GoogleOptions
{
    public const string Section = "Google";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    public bool Enabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <param name="HostedDomain">Set when the address belongs to a Google Workspace organisation.</param>
public sealed record GoogleProfile(string Subject, string Email, bool EmailVerified, string? Name, string? HostedDomain)
{
    /// <summary>
    /// Google runs the mailbox, so its "verified" flag proves ownership today. For other addresses it only proves that the
    /// user owned the address once, which is not enough to open an existing account.
    /// </summary>
    public bool GoogleOwnsMailbox =>
        EmailVerified && (Email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(HostedDomain));
}

public interface IGoogleAuthClient
{
    /// <summary>Swaps an authorization code for the user's verified Google profile.</summary>
    Task<GoogleProfile> ExchangeAsync(string code, string codeVerifier, string redirectUri, string nonce, CancellationToken ct);
}

public sealed class GoogleAuthClient(HttpClient http, IOptions<GoogleOptions> options, ILogger<GoogleAuthClient> logger) : IGoogleAuthClient
{
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    // Caches Google's signing keys and refreshes them when they rotate.
    private static readonly ConfigurationManager<OpenIdConnectConfiguration> Metadata = new(
        "https://accounts.google.com/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever());
    private static readonly JsonWebTokenHandler Handler = new();

    private sealed record TokenResponse([property: JsonPropertyName("id_token")] string? IdToken);

    private static AppException Failed() => new(401, "google_failed", "Google sign-in could not be completed. Please try again.");

    public async Task<GoogleProfile> ExchangeAsync(string code, string codeVerifier, string redirectUri, string nonce, CancellationToken ct)
    {
        var google = options.Value;
        if (!google.Enabled) throw AppException.NotFound("Google sign-in");

        string? idToken;
        OpenIdConnectConfiguration metadata;
        try
        {
            using var response = await http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = google.ClientId!,
                ["client_secret"] = google.ClientSecret!
            }), ct);
            if (!response.IsSuccessStatusCode)
            {
                // The body holds only an error code and description, never a credential.
                logger.LogWarning("Google rejected the code exchange: {Status} {Body}", (int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
                throw Failed();
            }
            idToken = (await response.Content.ReadFromJsonAsync<TokenResponse>(ct))?.IdToken;
            metadata = await Metadata.GetConfigurationAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Google could not be reached");
            throw AppException.Unavailable("Google sign-in is temporarily unavailable. Please try again.");
        }
        if (string.IsNullOrEmpty(idToken)) throw Failed();

        var result = await Handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = google.ClientId,
            IssuerSigningKeys = metadata.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
        });
        if (!result.IsValid)
        {
            logger.LogWarning(result.Exception, "Google returned an ID token that did not validate");
            Metadata.RequestRefresh();
            throw Failed();
        }

        string? Claim(string name) => result.Claims.TryGetValue(name, out var value) ? value?.ToString() : null;

        if (Claim("nonce") != nonce) throw Failed();
        if (Claim("sub") is not { Length: > 0 } subject || Claim("email") is not { Length: > 0 } email) throw Failed();

        var verified = string.Equals(Claim("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        return new GoogleProfile(subject, email, verified, Claim("name"), Claim("hd"));
    }
}
