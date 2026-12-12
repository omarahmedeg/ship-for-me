using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Notifications.Contracts;
using ShipForMe.Notifications.Data;
using ShipForMe.Notifications.Domain;
using ShipForMe.Notifications.Hubs;

namespace ShipForMe.Notifications.Services;

/// <summary>
/// Turns a <see cref="NotificationRequested"/> into deliveries: localises the message, applies the user's preferences,
/// sends email/SMS/push, stores the in-app notification and pushes it live over SignalR.
/// External channels run first: if one fails the whole message is retried and nothing is half-recorded.
/// </summary>
public sealed class NotificationDispatcher(
    NotificationsDb db, IEmailSender email, ISmsSender sms, IPushSender push, IHubContext<NotificationHub> hub,
    IOptions<AppOptions> app, ILogger<NotificationDispatcher> logger)
{
    private static readonly string[] AllChannels = [Channels.InApp, Channels.Email, Channels.Sms, Channels.Push];

    public async Task DispatchAsync(NotificationRequested m, CancellationToken ct)
    {
        if (!TemplateCatalog.TryGet(m.Type, out var template))
        {
            logger.LogWarning("No template for notification type {Type}; dropping", m.Type);
            return;
        }
        if (m.UserId == Guid.Empty) return;

        var contact = await db.Contacts.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == m.UserId, ct);
        var prefs = await db.Preferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == m.UserId, ct) ?? new NotificationPreference { UserId = m.UserId };

        var locale = contact?.Locale ?? "en";
        var rendered = TemplateCatalog.Render(template, locale, m.Data);
        var path = TemplateCatalog.UrlFor(m.Type, m.Data);
        var actionUrl = m.Data is not null && m.Data.TryGetValue("link", out var link) && !string.IsNullOrWhiteSpace(link)
            ? link
            : path is null ? null : app.Value.BaseUrl.TrimEnd('/') + "/" + (locale.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en") + path;

        var explicitChannels = m.Channels is { Length: > 0 } ? m.Channels.Where(c => AllChannels.Contains(c)).ToHashSet() : null;
        bool Wants(string channel, bool templateDefault, bool userPreference) =>
            explicitChannels is not null
                ? explicitChannels.Contains(channel)
                : templateDefault && (template.Category == Category.Security || userPreference);

        var toEmail = m.ToEmail ?? contact?.Email;
        var toPhone = m.ToPhone ?? contact?.Phone;

        // ---- external channels
        if (Wants(Channels.Email, template.Email, prefs.Email) && !string.IsNullOrWhiteSpace(toEmail))
            await email.SendAsync(toEmail, rendered.Title, rendered.Body, actionUrl, locale, ct);

        var smsDefault = template.Category == Category.Transactional && prefs.Sms; // opt-in only
        if (Wants(Channels.Sms, smsDefault, prefs.Sms) && !string.IsNullOrWhiteSpace(toPhone))
            await sms.SendAsync(toPhone, $"{rendered.Title}: {rendered.Body}", ct);

        if (Wants(Channels.Push, template.Push, prefs.Push))
        {
            var tokens = await db.Devices.AsNoTracking().Where(d => d.UserId == m.UserId).Select(d => d.Token).ToListAsync(ct);
            if (tokens.Count > 0)
            {
                var gone = await push.SendAsync(tokens, rendered.Title, rendered.Body, actionUrl, ct);
                if (gone.Count > 0) await db.Devices.Where(d => gone.Contains(d.Token)).ExecuteDeleteAsync(ct);
            }
        }

        // ---- in-app
        if (!Wants(Channels.InApp, template.InApp, true)) return;

        var notification = new Notification
        {
            UserId = m.UserId,
            Type = m.Type,
            Title = Truncate(rendered.Title, 200),
            Body = Truncate(rendered.Body, 1000),
            Url = path,
            DataJson = m.Data is null ? null : JsonSerializer.Serialize(m.Data)
        };
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);

        try
        {
            await hub.Clients.User(m.UserId.ToString()).SendAsync("notification", NotificationDto.From(notification), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live notification push failed for {User}", m.UserId);
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
