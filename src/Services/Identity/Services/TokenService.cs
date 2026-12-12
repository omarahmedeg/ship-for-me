using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ShipForMe.BuildingBlocks.Hosting;
using ShipForMe.Identity.Domain;

namespace ShipForMe.Identity.Services;

public record ClientInfo(string? Ip, string? UserAgent, string? DeviceId)
{
    public static ClientInfo From(HttpContext ctx) => new(
        ctx.Connection.RemoteIpAddress?.ToString(),
        ctx.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua[..Math.Min(ua.Length, 500)] : null,
        ctx.Request.Headers["X-Device-Id"].FirstOrDefault());
}

public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions _jwt = options.Value;
    private static readonly JsonWebTokenHandler Handler = new();

    public int AccessTokenSeconds => _jwt.AccessTokenMinutes * 60;

    public (string Token, string Jti, DateTimeOffset ExpiresAt) CreateAccessToken(AppUser user, IEnumerable<string> roles, Guid sessionId)
    {
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(_jwt.AccessTokenMinutes);
        var jti = Guid.NewGuid().ToString("N");

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("email", user.Email!),
            new("name", user.FullName),
            new("locale", user.Locale),
            new("jti", jti),
            new("sid", sessionId.ToString()),
            new("tfa", user.TwoFactorEnabled ? "1" : "0")
        };
        claims.AddRange(roles.Select(r => new Claim("role", r)));

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = now.UtcDateTime,
            IssuedAt = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(_jwt.CreateKey(), SecurityAlgorithms.HmacSha256)
        });

        return (token, jti, expires);
    }

    public (string Raw, RefreshToken Entity) CreateRefreshToken(Guid userId, Guid familyId, ClientInfo client)
    {
        var raw = Base64Url(RandomNumberGenerator.GetBytes(48));
        var entity = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(raw),
            CreatedAt = clock.GetUtcNow(),
            ExpiresAt = clock.GetUtcNow().AddDays(_jwt.RefreshTokenDays),
            UserAgent = client.UserAgent,
            IpAddress = client.Ip,
            DeviceId = client.DeviceId
        };
        return (raw, entity);
    }

    public static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
