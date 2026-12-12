using FluentValidation;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Streams;
using ShipForMe.Contracts.Trust;
using ShipForMe.Disputes.Data;
using ShipForMe.Disputes.Domain;

namespace ShipForMe.Disputes.Services;

public record OpenDisputeRequest(Guid OrderId, string Reason, string Description, Guid[]? FileIds);
public record PostMessageRequest(string Body, Guid[]? FileIds, bool Internal = false);
public record ResolveDisputeRequest(string Resolution, decimal? RefundAmount, Guid? AtFaultUserId, string Note);

public record DisputeMessageDto(Guid Id, Guid AuthorId, bool IsStaff, bool IsInternal, string Body, Guid[] FileIds, DateTimeOffset CreatedAt);
public record DisputeDto(
    Guid Id, Guid OrderId, Guid OpenedBy, Guid TravelerId, Guid RequesterId, string Reason, string Status,
    string Currency, decimal MaxRefundable, DateTimeOffset ResponseDueAt, bool Overdue, Guid? AssignedTo,
    string? Resolution, decimal? RefundAmount, string? ResolutionNote, DateTimeOffset? ResolvedAt,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public record DisputeDetailDto(DisputeDto Dispute, IReadOnlyList<DisputeMessageDto> Messages);

public class OpenDisputeValidator : AbstractValidator<OpenDisputeRequest>
{
    public OpenDisputeValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Reason).Must(r => DisputeReasons.All.Contains(r)).WithMessage("Unknown reason.");
        RuleFor(x => x.Description).NotEmpty().MinimumLength(20).MaximumLength(4000);
        RuleFor(x => x.FileIds).Must(f => f is null || f.Length <= 10).WithMessage("At most 10 attachments.");
    }
}

public class PostMessageValidator : AbstractValidator<PostMessageRequest>
{
    public PostMessageValidator()
    {
        RuleFor(x => x.Body).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.FileIds).Must(f => f is null || f.Length <= 10).WithMessage("At most 10 attachments.");
    }
}

public class ResolveDisputeValidator : AbstractValidator<ResolveDisputeRequest>
{
    public ResolveDisputeValidator()
    {
        RuleFor(x => x.Resolution).NotEmpty();
        RuleFor(x => x.Note).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.RefundAmount).GreaterThanOrEqualTo(0).When(x => x.RefundAmount is not null);
    }
}

public sealed class DisputeService(DisputesDb db, IPublishEndpoint bus, IAuditLog audit, IFraudSignals fraud, IAnalytics analytics, TimeProvider clock)
{
    private static readonly string[] DisputableStatuses =
        [OrderStatuses.Funded, OrderStatuses.ItemPurchased, OrderStatuses.InTransit, OrderStatuses.Delivered, OrderStatuses.OnHold];

    public async Task<DisputeDto> OpenAsync(Guid userId, OpenDisputeRequest req, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.OrderId == req.OrderId, ct)
                    ?? throw AppException.NotFound("Order", req.OrderId);
        if (userId != order.TravelerId && userId != order.RequesterId) throw AppException.NotFound("Order", req.OrderId);
        if (!DisputableStatuses.Contains(order.Status))
            throw AppException.Conflict("dispute_not_allowed",
                order.Status == OrderStatuses.AwaitingPayment
                    ? "Nothing has been paid yet. You can simply cancel this order."
                    : $"A dispute cannot be opened while the order is {order.Status}.");

        var now = clock.GetUtcNow();
        var dispute = Dispute.Open(order, userId, req.Reason, req.Description.Trim(), req.FileIds ?? [], now);
        db.Disputes.Add(dispute);

        await bus.Publish(new DisputeOpened(dispute.Id, dispute.OrderId, userId, dispute.TravelerId, dispute.RequesterId, dispute.Reason), ct);
        await bus.Publish(new NotificationRequested(dispute.Counterparty(userId), "dispute.opened",
            new() { ["orderId"] = dispute.OrderId.ToString(), ["disputeId"] = dispute.Id.ToString() }), ct);
        fraud.Emit(FraudSignalTypes.DisputeOpened, userId, dispute.MaxRefundable,
            new() { ["orderId"] = dispute.OrderId.ToString(), ["reason"] = dispute.Reason });
        audit.Record("dispute.opened", "dispute", dispute.Id.ToString(), new { dispute.OrderId, dispute.Reason }, userId);
        analytics.Track("dispute.opened", userId, dispute.OrderId, dispute.MaxRefundable, dispute.Currency, new() { ["reason"] = dispute.Reason });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("dispute_exists", "There is already an open dispute for this order.");
        }
        return ToDto(dispute, now);
    }

    public async Task<PagedResult<DisputeDto>> MineAsync(Guid userId, string? status, int? page, int? pageSize, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var query = db.Disputes.AsNoTracking().Where(d => d.TravelerId == userId || d.RequesterId == userId);
        if (Enum.TryParse<DisputeStatus>(status, true, out var s)) query = query.Where(d => d.Status == s);
        return await query.OrderByDescending(d => d.UpdatedAt).ToPagedAsync(d => ToDto(d, now), page, pageSize, ct);
    }

    public async Task<DisputeDetailDto> GetAsync(Guid id, Guid userId, bool isStaff, CancellationToken ct)
    {
        var d = await db.Disputes.AsNoTracking().Include(x => x.Messages).SingleOrDefaultAsync(x => x.Id == id, ct)
                ?? throw AppException.NotFound("Dispute", id);
        if (!isStaff && !d.IsParticipant(userId)) throw AppException.NotFound("Dispute", id);

        var messages = d.Messages.Where(m => isStaff || !m.IsInternal).OrderBy(m => m.CreatedAt)
            .Select(m => new DisputeMessageDto(m.Id, m.AuthorId, m.IsStaff, m.IsInternal, m.Body, m.FileIds, m.CreatedAt)).ToList();
        return new DisputeDetailDto(ToDto(d, clock.GetUtcNow()), messages);
    }

    public async Task<DisputeMessageDto> PostMessageAsync(Guid id, Guid userId, bool isStaff, PostMessageRequest req, CancellationToken ct)
    {
        var d = await db.Disputes.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Dispute", id);
        if (!isStaff && !d.IsParticipant(userId)) throw AppException.NotFound("Dispute", id);

        var message = d.AddMessage(userId, isStaff, req.Internal, req.Body.Trim(), req.FileIds ?? [], clock.GetUtcNow());

        if (!message.IsInternal)
        {
            var recipients = isStaff ? new[] { d.TravelerId, d.RequesterId } : [d.Counterparty(userId)];
            foreach (var r in recipients)
                await bus.Publish(new NotificationRequested(r, "dispute.message",
                    new() { ["orderId"] = d.OrderId.ToString(), ["disputeId"] = d.Id.ToString() }), ct);
        }
        await db.SaveChangesAsync(ct);
        return new DisputeMessageDto(message.Id, message.AuthorId, message.IsStaff, message.IsInternal, message.Body, message.FileIds, message.CreatedAt);
    }

    // ---------------------------------------------------------------- staff

    public async Task<PagedResult<DisputeDto>> AdminListAsync(string? status, bool? overdue, Guid? assignedTo, int? page, int? pageSize, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var query = db.Disputes.AsNoTracking().AsQueryable();
        if (Enum.TryParse<DisputeStatus>(status, true, out var s)) query = query.Where(d => d.Status == s);
        if (overdue == true) query = query.Where(d => d.Status != DisputeStatus.Resolved && d.ResponseDueAt < now);
        if (assignedTo is { } a) query = query.Where(d => d.AssignedTo == a);
        return await query.OrderBy(d => d.ResponseDueAt).ToPagedAsync(d => ToDto(d, now), page, pageSize, ct);
    }

    public async Task<DisputeDto> AssignAsync(Guid id, Guid staffId, CancellationToken ct)
    {
        var d = await db.Disputes.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Dispute", id);
        d.Assign(staffId);
        audit.Record("dispute.assigned", "dispute", id.ToString(), actorId: staffId);
        await db.SaveChangesAsync(ct);
        return ToDto(d, clock.GetUtcNow());
    }

    public async Task<DisputeDto> ResolveAsync(Guid id, Guid staffId, ResolveDisputeRequest req, CancellationToken ct)
    {
        var d = await db.Disputes.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Dispute", id);
        var now = clock.GetUtcNow();
        d.Resolve(staffId, req.Resolution, req.RefundAmount, req.AtFaultUserId, req.Note.Trim(), now);

        await bus.Publish(new DisputeResolved(d.Id, d.OrderId, d.TravelerId, d.RequesterId, d.Resolution!, d.RefundAmount, d.AtFaultUserId, d.ResolutionNote), ct);
        foreach (var uid in new[] { d.TravelerId, d.RequesterId })
            await bus.Publish(new NotificationRequested(uid, "dispute.resolved",
                new() { ["orderId"] = d.OrderId.ToString(), ["disputeId"] = d.Id.ToString(), ["resolution"] = ResolutionLabel(d.Resolution!) }), ct);

        audit.Record("dispute.resolved", "dispute", id.ToString(),
            new { d.Resolution, d.RefundAmount, d.AtFaultUserId }, staffId);
        analytics.Track("dispute.resolved", null, d.OrderId, d.RefundAmount, d.Currency, new() { ["resolution"] = d.Resolution! });

        await db.SaveChangesAsync(ct);
        return ToDto(d, now);
    }

    private static string ResolutionLabel(string r) => r switch
    {
        DisputeResolutions.ReleaseToTraveler => "payment released to the traveler",
        DisputeResolutions.RefundRequester => "full refund to the requester",
        _ => "partial refund"
    };

    internal static DisputeDto ToDto(Dispute d, DateTimeOffset now) => new(
        d.Id, d.OrderId, d.OpenedBy, d.TravelerId, d.RequesterId, d.Reason, d.Status.ToString(), d.Currency,
        d.MaxRefundable, d.ResponseDueAt, d.Status != DisputeStatus.Resolved && now > d.ResponseDueAt, d.AssignedTo,
        d.Resolution, d.RefundAmount, d.ResolutionNote, d.ResolvedAt, d.CreatedAt, d.UpdatedAt);
}
