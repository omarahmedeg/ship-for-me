using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Notifications.Contracts;
using ShipForMe.Notifications.Data;
using ShipForMe.Notifications.Domain;

namespace ShipForMe.Notifications.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();

        g.MapGet("/", async (bool? unreadOnly, int? page, int? pageSize, ICurrentUser user, NotificationsDb db, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            var query = db.Notifications.AsNoTracking().Where(n => n.UserId == uid);
            if (unreadOnly == true) query = query.Where(n => n.ReadAt == null);
            return TypedResults.Ok(await query.OrderByDescending(n => n.CreatedAt).ToPagedAsync(NotificationDto.From, page, pageSize, ct));
        });

        g.MapGet("/unread-count", async (ICurrentUser user, NotificationsDb db, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            return TypedResults.Ok(new UnreadCountDto(await db.Notifications.CountAsync(n => n.UserId == uid && n.ReadAt == null, ct)));
        });

        g.MapPost("/{id:guid}/read", async (Guid id, ICurrentUser user, NotificationsDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            await db.Notifications.Where(n => n.Id == id && n.UserId == uid && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
            return TypedResults.NoContent();
        });

        g.MapPost("/read-all", async (ICurrentUser user, NotificationsDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            await db.Notifications.Where(n => n.UserId == uid && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
            return TypedResults.NoContent();
        });

        g.MapGet("/preferences", async (ICurrentUser user, NotificationsDb db, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            var p = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == uid, ct) ?? new NotificationPreference { UserId = uid };
            return TypedResults.Ok(new PreferencesDto(p.Email, p.Sms, p.Push));
        });

        g.MapPut("/preferences", async (PreferencesDto req, ICurrentUser user, NotificationsDb db, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            var p = await db.Preferences.SingleOrDefaultAsync(x => x.UserId == uid, ct);
            if (p is null) { p = new NotificationPreference { UserId = uid }; db.Preferences.Add(p); }
            p.Email = req.Email;
            p.Sms = req.Sms;
            p.Push = req.Push;
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(req);
        });

        // The browser needs the VAPID public key to subscribe. Empty means push is not configured.
        g.MapGet("/push/config", (Microsoft.Extensions.Options.IOptions<ShipForMe.Notifications.Services.WebPushOptions> o) =>
            TypedResults.Ok(new PushConfigDto(o.Value.PublicKey)));

        g.MapPost("/devices", async (RegisterDeviceRequest req, ICurrentUser user, NotificationsDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            var device = await db.Devices.SingleOrDefaultAsync(d => d.Token == req.Token, ct);
            if (device is null)
            {
                db.Devices.Add(new DeviceToken { UserId = uid, Token = req.Token, Platform = req.Platform });
            }
            else
            {
                device.UserId = uid; // a device changing hands follows the signed-in user
                device.LastSeenAt = clock.GetUtcNow();
            }
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        }).WithValidation<RegisterDeviceRequest>();

        g.MapDelete("/devices/{token}", async (string token, ICurrentUser user, NotificationsDb db, CancellationToken ct) =>
        {
            var uid = user.RequiredUserId;
            await db.Devices.Where(d => d.Token == token && d.UserId == uid).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });
    }
}
