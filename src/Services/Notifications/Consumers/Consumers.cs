using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Notifications.Data;
using ShipForMe.Notifications.Domain;
using ShipForMe.Notifications.Services;

namespace ShipForMe.Notifications.Consumers;

public sealed class NotificationRequestedConsumer(NotificationDispatcher dispatcher) : IConsumer<NotificationRequested>
{
    public Task Consume(ConsumeContext<NotificationRequested> context) =>
        dispatcher.DispatchAsync(context.Message, context.CancellationToken);
}

public sealed class UserRegisteredConsumer(NotificationsDb db, NotificationDispatcher dispatcher) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        if (await db.Contacts.AnyAsync(c => c.UserId == m.UserId, ct)) return;

        db.Contacts.Add(new UserContact { UserId = m.UserId, Email = m.Email, Phone = m.Phone, Locale = m.Locale, FullName = m.FullName });
        await db.SaveChangesAsync(ct);

        await dispatcher.DispatchAsync(new NotificationRequested(m.UserId, "account.welcome",
            new() { ["name"] = m.FullName }, ToEmail: m.Email), ct);
    }
}

public sealed class UserContactChangedConsumer(NotificationsDb db) : IConsumer<UserContactChanged>
{
    public async Task Consume(ConsumeContext<UserContactChanged> context)
    {
        var m = context.Message;
        var c = await db.Contacts.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (c is null) { c = new UserContact { UserId = m.UserId }; db.Contacts.Add(c); }
        c.Email = m.Email;
        c.Phone = m.Phone;
        c.Locale = m.Locale;
        c.FullName = m.FullName;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
