using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Identity.Contracts;
using ShipForMe.Identity.Data;
using ShipForMe.Identity.Domain;
using ShipForMe.Identity.Services;

namespace ShipForMe.Identity.Endpoints;

public static class AdminUserEndpoints
{
    private static readonly string[] AllowedRoles = [Roles.User, Roles.Admin, Roles.Support, Roles.Moderator];

    public static void MapAdminUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/users").WithTags("Admin").RequireAuthorization(Policies.Staff);

        group.MapGet("/", async (string? search, string? status, int? page, int? pageSize, IdentityDb db, CancellationToken ct) =>
        {
            var query = db.Users.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = $"%{search.Trim()}%";
                query = query.Where(u => EF.Functions.ILike(u.Email!, term) || EF.Functions.ILike(u.FullName, term));
            }
            query = status switch
            {
                "blocked" => query.Where(u => u.IsBlocked),
                "active" => query.Where(u => !u.IsBlocked),
                "unverified" => query.Where(u => !u.EmailConfirmed),
                _ => query
            };

            var result = await query.OrderByDescending(u => u.CreatedAt).ToPagedAsync(page, pageSize, ct);
            var ids = result.Items.Select(u => u.Id).ToList();
            var roleMap = await LoadRolesAsync(db, ids, ct);

            return TypedResults.Ok(new PagedResult<AdminUserDto>(
                [.. result.Items.Select(u => ToDto(u, roleMap))], result.Total, result.Page, result.PageSize));
        });

        group.MapGet("/{id:guid}", async (Guid id, IdentityDb db, CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct)
                       ?? throw AppException.NotFound("User", id);
            return TypedResults.Ok(ToDto(user, await LoadRolesAsync(db, [id], ct)));
        });

        group.MapPost("/{id:guid}/block", async (Guid id, BlockUserRequest req, ICurrentUser current, ModerationService moderation, CancellationToken ct) =>
        {
            if (id == current.UserId) throw AppException.BadRequest("self_block", "You cannot block your own account.");
            await moderation.BlockAsync(id, req.Reason, current.UserId, "admin", ct);
            return TypedResults.NoContent();
        }).WithValidation<BlockUserRequest>();

        group.MapPost("/{id:guid}/unblock", async (Guid id, ICurrentUser current, ModerationService moderation, CancellationToken ct) =>
        {
            await moderation.UnblockAsync(id, current.UserId, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/{id:guid}/role", async (Guid id, SetRoleRequest req, UserManager<AppUser> users,
            IAuditLog audit, IdentityDb db, CancellationToken ct) =>
        {
            if (!AllowedRoles.Contains(req.Role)) throw AppException.BadRequest("invalid_role", "Unknown role.");
            var user = await users.FindByIdAsync(id.ToString()) ?? throw AppException.NotFound("User", id);

            var current = await users.GetRolesAsync(user);
            await users.RemoveFromRolesAsync(user, current);
            await users.AddToRoleAsync(user, req.Role);
            await users.UpdateSecurityStampAsync(user);

            audit.Record("user.role_changed", "user", id.ToString(), new { from = current, to = req.Role });
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        }).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Dictionary<Guid, string[]>> LoadRolesAsync(IdentityDb db, List<Guid> ids, CancellationToken ct)
    {
        var rows = await (from ur in db.UserRoles
                          join r in db.Roles on ur.RoleId equals r.Id
                          where ids.Contains(ur.UserId)
                          select new { ur.UserId, r.Name }).ToListAsync(ct);
        return rows.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToArray());
    }

    private static AdminUserDto ToDto(AppUser u, Dictionary<Guid, string[]> roles) => new(
        u.Id, u.Email!, u.FullName, u.PhoneNumber, u.EmailConfirmed, u.PhoneNumberConfirmed, u.TwoFactorEnabled,
        u.IsBlocked, u.BlockedReason, roles.GetValueOrDefault(u.Id, []), u.CreatedAt, u.LastLoginAt);
}
