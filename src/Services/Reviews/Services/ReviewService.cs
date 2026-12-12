using FluentValidation;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Orders;
using ShipForMe.Contracts.Trust;
using ShipForMe.Reviews.Data;
using ShipForMe.Reviews.Domain;

namespace ShipForMe.Reviews.Services;

public record SubmitReviewRequest(Guid OrderId, int Rating, string? Comment);
public record ReviewDto(Guid Id, Guid OrderId, string ReviewerName, string RevieweeRole, int Rating, string? Comment, DateTimeOffset CreatedAt);
public record OrderReviewsDto(ReviewDto? Mine, ReviewDto? Theirs, bool TheirsRevealed, bool CanReview);
public record RatingSummaryDto(Guid UserId, double Average, int Count, IReadOnlyDictionary<int, int> Distribution);

public class SubmitReviewValidator : AbstractValidator<SubmitReviewRequest>
{
    public SubmitReviewValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}

/// <summary>
/// Reviews are double-blind: neither side sees the other's review until both have submitted, or until the
/// reveal window has passed. That stops retaliation and keeps the ratings honest.
/// </summary>
public sealed class ReviewService(ReviewsDb db, IPublishEndpoint bus, IAuditLog audit, TimeProvider clock)
{
    public static readonly TimeSpan ReviewWindow = TimeSpan.FromDays(30);
    public static readonly TimeSpan RevealAfter = TimeSpan.FromDays(14);

    public async Task<ReviewDto> SubmitAsync(Guid userId, SubmitReviewRequest req, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.OrderId == req.OrderId, ct)
                    ?? throw AppException.NotFound("Order", req.OrderId);
        if (userId != order.TravelerId && userId != order.RequesterId) throw AppException.NotFound("Order", req.OrderId);
        if (order.Status != OrderStatuses.Completed || order.CompletedAt is null)
            throw AppException.Conflict("order_not_completed", "You can review an order once it is completed.");

        var now = clock.GetUtcNow();
        if (now - order.CompletedAt > ReviewWindow)
            throw AppException.Conflict("review_window_closed", "The review period for this order has ended.");

        var comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
        var leak = ContactInfoDetector.Inspect(comment);
        if (leak.IsLeak)
            throw AppException.Unprocessable("contact_info_not_allowed", "Reviews cannot contain contact details or links.");

        var revieweeIsTraveler = userId == order.RequesterId;
        var review = new Review
        {
            OrderId = order.OrderId,
            ReviewerId = userId,
            RevieweeId = revieweeIsTraveler ? order.TravelerId : order.RequesterId,
            RevieweeRole = revieweeIsTraveler ? "traveler" : "requester",
            Rating = req.Rating,
            Comment = comment
        };
        db.Reviews.Add(review);

        await bus.Publish(new ReviewSubmitted(review.Id, review.OrderId, userId, review.RevieweeId, review.Rating, now), ct);
        await bus.Publish(new NotificationRequested(review.RevieweeId, "review.received",
            new() { ["orderId"] = order.OrderId.ToString() }), ct);
        audit.Record("review.submitted", "review", review.Id.ToString(), new { review.Rating }, userId);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw AppException.Conflict("already_reviewed", "You already reviewed this order.");
        }

        return await ToDtoAsync(review, ct);
    }

    public async Task<OrderReviewsDto> ForOrderAsync(Guid orderId, Guid userId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.OrderId == orderId, ct)
                    ?? throw AppException.NotFound("Order", orderId);
        if (userId != order.TravelerId && userId != order.RequesterId) throw AppException.NotFound("Order", orderId);

        var reviews = await db.Reviews.AsNoTracking().Where(r => r.OrderId == orderId).ToListAsync(ct);
        var mine = reviews.FirstOrDefault(r => r.ReviewerId == userId);
        var theirs = reviews.FirstOrDefault(r => r.ReviewerId != userId);
        var revealed = IsRevealed(order, reviews.Count);

        var canReview = mine is null && order.Status == OrderStatuses.Completed && order.CompletedAt is not null
                        && clock.GetUtcNow() - order.CompletedAt <= ReviewWindow;

        return new OrderReviewsDto(
            mine is null ? null : await ToDtoAsync(mine, ct),
            revealed && theirs is not null ? await ToDtoAsync(theirs, ct) : null,
            revealed, canReview);
    }

    public async Task<PagedResult<ReviewDto>> ForUserAsync(Guid userId, string? role, int? page, int? pageSize, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - RevealAfter;

        // Visible = both sides reviewed, or the order completed long enough ago.
        var query = db.Reviews.AsNoTracking()
            .Where(r => r.RevieweeId == userId)
            .Where(r => db.Reviews.Count(o => o.OrderId == r.OrderId) >= 2 ||
                        db.Orders.Any(o => o.OrderId == r.OrderId && o.CompletedAt < cutoff));
        if (role is "traveler" or "requester") query = query.Where(r => r.RevieweeRole == role);

        var result = await query.OrderByDescending(r => r.CreatedAt).ToPagedAsync(page, pageSize, ct);
        var names = await NamesAsync(result.Items.Select(r => r.ReviewerId), ct);
        return new PagedResult<ReviewDto>(result.Items.Select(r => Map(r, names)).ToList(), result.Total, result.Page, result.PageSize);
    }

    public async Task<RatingSummaryDto> SummaryAsync(Guid userId, CancellationToken ct)
    {
        var ratings = await db.Reviews.AsNoTracking().Where(r => r.RevieweeId == userId).GroupBy(r => r.Rating)
            .Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync(ct);
        var total = ratings.Sum(r => r.Count);
        var average = total == 0 ? 0 : Math.Round(ratings.Sum(r => r.Rating * r.Count) / (double)total, 2);
        var distribution = Enumerable.Range(1, 5).ToDictionary(i => i, i => ratings.FirstOrDefault(r => r.Rating == i)?.Count ?? 0);
        return new RatingSummaryDto(userId, average, total, distribution);
    }

    // ---------------------------------------------------------------- moderation

    public async Task<PagedResult<ReviewDto>> AdminListAsync(bool? hidden, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Reviews.AsNoTracking().AsQueryable();
        if (hidden is { } h) query = query.Where(r => r.CommentHidden == h);
        var result = await query.OrderByDescending(r => r.CreatedAt).ToPagedAsync(page, pageSize, ct);
        var names = await NamesAsync(result.Items.Select(r => r.ReviewerId), ct);
        return new PagedResult<ReviewDto>(result.Items.Select(r => Map(r, names, includeHidden: true)).ToList(), result.Total, result.Page, result.PageSize);
    }

    /// <summary>Hides only the written comment; the star rating still counts toward the reputation score.</summary>
    public async Task SetHiddenAsync(Guid reviewId, bool hidden, Guid adminId, CancellationToken ct)
    {
        var review = await db.Reviews.SingleOrDefaultAsync(r => r.Id == reviewId, ct) ?? throw AppException.NotFound("Review", reviewId);
        review.CommentHidden = hidden;
        review.HiddenBy = hidden ? adminId : null;
        audit.Record(hidden ? "review.hidden" : "review.unhidden", "review", reviewId.ToString(), actorId: adminId);
        await db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- helpers

    private bool IsRevealed(OrderInfo order, int reviewCount) =>
        reviewCount >= 2 || (order.CompletedAt is { } c && clock.GetUtcNow() - c > RevealAfter);

    private async Task<ReviewDto> ToDtoAsync(Review r, CancellationToken ct)
    {
        var names = await NamesAsync([r.ReviewerId], ct);
        return Map(r, names);
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var set = ids.Distinct().ToList();
        return await db.Names.AsNoTracking().Where(n => set.Contains(n.UserId)).ToDictionaryAsync(n => n.UserId, n => n.DisplayName, ct);
    }

    private static ReviewDto Map(Review r, Dictionary<Guid, string> names, bool includeHidden = false) => new(
        r.Id, r.OrderId, names.GetValueOrDefault(r.ReviewerId, "Member"), r.RevieweeRole, r.Rating,
        r.CommentHidden && !includeHidden ? null : r.Comment, r.CreatedAt);
}
