using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Identity;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Profiles;
using ShipForMe.Contracts.Trust;
using ShipForMe.Profiles.Data;
using ShipForMe.Profiles.Domain;
using ShipForMe.Profiles.Services;

namespace ShipForMe.Profiles.Consumers;

/// <summary>Creates the profile as soon as an account exists.</summary>
public sealed class UserRegisteredConsumer(ProfilesDb db) : IConsumer<UserRegistered>
{
    public async Task Consume(ConsumeContext<UserRegistered> context)
    {
        var m = context.Message;
        if (await db.Profiles.AnyAsync(p => p.UserId == m.UserId, context.CancellationToken)) return;

        db.Profiles.Add(new Profile
        {
            UserId = m.UserId,
            FullName = m.FullName,
            Email = m.Email,
            Phone = m.Phone,
            Locale = m.Locale,
            CreatedAt = m.At
        });
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class UserContactChangedConsumer(ProfilesDb db) : IConsumer<UserContactChanged>
{
    public async Task Consume(ConsumeContext<UserContactChanged> context)
    {
        var m = context.Message;
        var p = await db.Profiles.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (p is null) return;
        p.FullName = m.FullName;
        p.Email = m.Email;
        p.Phone = m.Phone;
        p.Locale = m.Locale;
        p.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class FileScannedConsumer(ProfilesDb db) : IConsumer<FileScanned>
{
    public async Task Consume(ConsumeContext<FileScanned> context)
    {
        var m = context.Message;
        var file = await db.KnownFiles.SingleOrDefaultAsync(f => f.FileId == m.FileId, context.CancellationToken);
        if (file is null)
            db.KnownFiles.Add(new KnownFile { FileId = m.FileId, OwnerId = m.OwnerId, Purpose = m.Purpose, Status = m.Status });
        else
            file.Status = m.Status;
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class ReviewSubmittedConsumer(ProfilesDb db, ProfileService service) : IConsumer<ReviewSubmitted>
{
    public async Task Consume(ConsumeContext<ReviewSubmitted> context)
    {
        var m = context.Message;
        var p = await db.Profiles.SingleOrDefaultAsync(x => x.UserId == m.RevieweeId, context.CancellationToken);
        if (p is null) return;
        p.RatingSum += m.Rating;
        p.RatingCount++;
        await service.RecalculateAndPublishAsync(p, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class OrderCompletedConsumer(ProfilesDb db, ProfileService service) : IConsumer<OrderCompleted>
{
    public async Task Consume(ConsumeContext<OrderCompleted> context)
    {
        var m = context.Message;
        var ids = new[] { m.TravelerId, m.RequesterId };
        var profiles = await db.Profiles.Where(p => ids.Contains(p.UserId)).ToListAsync(context.CancellationToken);
        foreach (var p in profiles)
        {
            p.CompletedOrders++;
            await service.RecalculateAndPublishAsync(p, context.CancellationToken);
        }
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

public sealed class DisputeResolvedConsumer(ProfilesDb db, ProfileService service) : IConsumer<DisputeResolved>
{
    public async Task Consume(ConsumeContext<DisputeResolved> context)
    {
        if (context.Message.AtFaultUserId is not { } faultId) return;
        var p = await db.Profiles.SingleOrDefaultAsync(x => x.UserId == faultId, context.CancellationToken);
        if (p is null) return;
        p.DisputesLost++;
        await service.RecalculateAndPublishAsync(p, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}

/// <summary>Fraud asked for a fresh identity check: the user must re-verify before transacting again.</summary>
public sealed class RequireStepUpKycConsumer(ProfilesDb db, ProfileService service) : IConsumer<RequireStepUpKycCommand>
{
    public async Task Consume(ConsumeContext<RequireStepUpKycCommand> context)
    {
        var m = context.Message;
        var p = await db.Profiles.SingleOrDefaultAsync(x => x.UserId == m.UserId, context.CancellationToken);
        if (p is null || p.KycStatus == KycStatus.Pending) return;

        p.KycStatus = KycStatus.Required;
        await service.RecalculateAndPublishAsync(p, context.CancellationToken);
        await context.Publish(new NotificationRequested(p.UserId, "kyc.required",
            new() { ["name"] = p.FullName, ["reason"] = m.Reason }), context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
