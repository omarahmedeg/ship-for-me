using Microsoft.AspNetCore.Http;

namespace ShipForMe.BuildingBlocks.Common;

public static class Roles
{
    public const string User = "user";
    public const string Admin = "admin";
    public const string Support = "support";
    public const string Moderator = "moderator";
}

public static class Policies
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    Guid RequiredUserId { get; }
    string? Role { get; }
    bool IsAuthenticated { get; }
    bool IsAdmin { get; }
    bool IsStaff { get; }
    string? IpAddress { get; }
    string? DeviceId { get; }
    string? Country { get; }
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private HttpContext? Ctx => accessor.HttpContext;

    public bool IsAuthenticated => Ctx?.User.Identity?.IsAuthenticated == true;

    public Guid? UserId
    {
        get
        {
            var sub = Ctx?.User.FindFirst("sub")?.Value;
            return Guid.TryParse(sub, out var id) ? id : null;
        }
    }

    public Guid RequiredUserId => UserId ?? throw AppException.Unauthorized();

    public string? Role => Ctx?.User.FindFirst("role")?.Value;

    public bool IsAdmin => Ctx?.User.IsInRole(Roles.Admin) == true;

    public bool IsStaff => IsAdmin || Ctx?.User.IsInRole(Roles.Support) == true || Ctx?.User.IsInRole(Roles.Moderator) == true;

    public string? IpAddress => Ctx?.Connection.RemoteIpAddress?.ToString();

    public string? DeviceId => Ctx?.Request.Headers["X-Device-Id"].FirstOrDefault();

    public string? Country => Ctx?.Request.Headers["X-Client-Country"].FirstOrDefault()
                              ?? Ctx?.Request.Headers["CF-IPCountry"].FirstOrDefault();
}
