using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Redis;

namespace ShipForMe.BuildingBlocks.Hosting;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "shipforme";
    public string Audience { get; set; } = "shipforme-api";

    /// <summary>HMAC signing key, at least 32 characters. Supplied from a secret store in production.</summary>
    public string SigningKey { get; set; } = "";

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;

    public SymmetricSecurityKey CreateKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}

public static class AuthenticationExtensions
{
    public static WebApplicationBuilder AddJwtAuthentication(this WebApplicationBuilder builder)
    {
        var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        if (jwt.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be set and at least 32 characters long.");

        builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
        var failClosed = builder.Configuration.GetValue("Security:DenylistFailClosed", true);

        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.CreateKey(),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role"
                };

                options.Events = new JwtBearerEvents
                {
                    // Browsers cannot set headers on WebSocket upgrades, so SignalR passes the token in the query string.
                    OnMessageReceived = ctx =>
                    {
                        var token = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                            ctx.Token = token;
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async ctx =>
                    {
                        var denylist = ctx.HttpContext.RequestServices.GetService<ITokenDenylist>();
                        if (denylist is null) return;

                        var sub = ctx.Principal?.FindFirst("sub")?.Value;
                        var jti = ctx.Principal?.FindFirst("jti")?.Value;
                        if (!Guid.TryParse(sub, out var userId)) { ctx.Fail("Invalid subject."); return; }

                        try
                        {
                            if (await denylist.IsRevokedAsync(userId, jti))
                                ctx.Fail("Token has been revoked.");
                        }
                        catch (Exception ex) when (failClosed)
                        {
                            ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                                .CreateLogger("Authentication")
                                .LogError(ex, "Token denylist unavailable; failing closed.");
                            ctx.Fail("Unable to verify token status.");
                        }
                        catch (Exception)
                        {
                            // fail open when explicitly configured
                        }
                    }
                };
            });

        // When enabled, staff endpoints need a token issued to a user who has two-factor authentication turned on ("tfa" claim).
        // Tokens are short-lived, so enabling 2FA takes effect on the next refresh.
        var requireStaffTfa = builder.Configuration.GetValue("Security:RequireStaffTwoFactor", false);
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Admin, p => { p.RequireRole(Roles.Admin); if (requireStaffTfa) p.RequireClaim("tfa", "1"); })
            .AddPolicy(Policies.Staff, p => { p.RequireRole(Roles.Admin, Roles.Support, Roles.Moderator); if (requireStaffTfa) p.RequireClaim("tfa", "1"); });

        return builder;
    }
}
