using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Media;
using ShipForMe.Contracts.Streams;
using ShipForMe.Requests.Contracts;
using ShipForMe.Requests.Data;
using ShipForMe.Requests.Domain;

namespace ShipForMe.Requests.Services;

public sealed class RequestService(
    RequestsDb db, IPublishEndpoint bus, IStreamOutbox stream, IAuditLog audit, IFraudSignals fraud,
    HybridCache cache, TimeProvider clock)
{
    public const string CacheTag = "requests";
    private const int MaxOpenRequestsPerUser = 20;
    private const decimal KycRequiredAboveItemPrice = 500m;

    public async Task<RequestDto> CreateAsync(Guid requesterId, RequestBody body, CancellationToken ct)
    {
        var requester = await db.Requesters.AsNoTracking().SingleOrDefaultAsync(r => r.UserId == requesterId, ct)
                        ?? throw new AppException(403, "account_setup", "Your account is still being set up. Please try again in a moment.");
        if (requester.IsBlocked) throw new AppException(403, "account_suspended", "This account has been suspended.");

        await GuardContentAsync(requesterId, body, ct);

        // Distinct code (not generic "forbidden") so the UI can send the user to identity verification.
        if (body.ItemPrice > KycRequiredAboveItemPrice && !requester.KycVerified)
            throw new AppException(403, "kyc_required_request", $"Verify your identity to request items worth more than {KycRequiredAboveItemPrice:0}.");

        var open = await db.Requests.CountAsync(r => r.RequesterId == requesterId && (r.Status == "Open" || r.Status == "Matched"), ct);
        if (open >= MaxOpenRequestsPerUser)
            throw AppException.Conflict("too_many_requests", $"You can have at most {MaxOpenRequestsPerUser} open requests.");

        await EnsureImagesAsync(requesterId, body.ImageFileIds, ct);

        var request = DeliveryRequest.Create(requesterId, body.Title, body.Description, body.Category,
            body.OriginCountry, body.OriginCity, body.DestinationCountry, body.DestinationCity,
            body.ItemUrl, body.ItemPrice, body.WeightKg, body.OfferedReward, body.Currency, body.NeededBy,
            body.ImageFileIds ?? []);
        db.Requests.Add(request);
        await PublishChangeAsync(request, ct);
        audit.Record("request.created", "request", request.Id.ToString(), actorId: requesterId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
        return ToDto(request, requester);
    }

    public async Task<RequestDto> UpdateAsync(Guid id, Guid userId, RequestBody body, CancellationToken ct)
    {
        var request = await RequireOwnedAsync(id, userId, ct);
        await GuardContentAsync(userId, body, ct);
        await EnsureImagesAsync(userId, body.ImageFileIds, ct);

        request.Update(body.Title, body.Description, body.Category, body.OriginCountry, body.OriginCity,
            body.DestinationCountry, body.DestinationCity, body.ItemUrl, body.ItemPrice, body.WeightKg,
            body.OfferedReward, body.Currency, body.NeededBy, body.ImageFileIds ?? []);
        await PublishChangeAsync(request, ct);
        audit.Record("request.updated", "request", id.ToString(), actorId: userId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
        return ToDto(request, await GetRequesterAsync(userId, ct));
    }

    public async Task CancelAsync(Guid id, Guid userId, bool isStaff, CancellationToken ct)
    {
        var request = isStaff
            ? await db.Requests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw AppException.NotFound("Request", id)
            : await RequireOwnedAsync(id, userId, ct);

        request.Cancel();
        await PublishChangeAsync(request, ct);
        audit.Record("request.cancelled", "request", id.ToString(), new { byStaff = isStaff }, userId);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
    }

    public async Task<RequestDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.Requests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Request", id);
        return ToDto(r, await GetRequesterAsync(r.RequesterId, ct));
    }

    public async Task<PagedResult<RequestDto>> SearchAsync(RequestSearchQuery q, CancellationToken ct)
    {
        var (page, size) = Paging.Normalize(q.Page, q.PageSize);
        if (page > 3) return await ExecuteSearchAsync(q, ct);

        var key = $"requests:search:{q.OriginCountry}:{q.DestinationCountry}:{q.OriginCity?.ToLowerInvariant()}:{q.DestinationCity?.ToLowerInvariant()}:" +
                  $"{q.Category}:{q.MaxWeightKg}:{q.MinReward}:{q.Q?.ToLowerInvariant()}:{q.Sort}:{page}:{size}";
        return await cache.GetOrCreateAsync(key, async token => await ExecuteSearchAsync(q, token),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(30), LocalCacheExpiration = TimeSpan.FromSeconds(15) },
            [CacheTag], ct);
    }

    private async Task<PagedResult<RequestDto>> ExecuteSearchAsync(RequestSearchQuery q, CancellationToken ct)
    {
        var query = db.Requests.AsNoTracking().Where(r => r.Status == "Open");

        if (!string.IsNullOrWhiteSpace(q.OriginCountry)) { var c = q.OriginCountry.ToUpperInvariant(); query = query.Where(r => r.OriginCountry == c); }
        if (!string.IsNullOrWhiteSpace(q.DestinationCountry)) { var c = q.DestinationCountry.ToUpperInvariant(); query = query.Where(r => r.DestinationCountry == c); }
        if (!string.IsNullOrWhiteSpace(q.OriginCity)) { var c = $"%{q.OriginCity.Trim()}%"; query = query.Where(r => EF.Functions.ILike(r.OriginCity, c)); }
        if (!string.IsNullOrWhiteSpace(q.DestinationCity)) { var c = $"%{q.DestinationCity.Trim()}%"; query = query.Where(r => EF.Functions.ILike(r.DestinationCity, c)); }
        if (!string.IsNullOrWhiteSpace(q.Category)) { var c = q.Category.ToLowerInvariant(); query = query.Where(r => r.Category == c); }
        if (q.MaxWeightKg is { } w) query = query.Where(r => r.WeightKg <= w);
        if (q.MinReward is { } minReward) query = query.Where(r => r.OfferedReward >= minReward);
        if (!string.IsNullOrWhiteSpace(q.Q)) { var term = $"%{q.Q.Trim()}%"; query = query.Where(r => EF.Functions.ILike(r.Title, term) || (r.Description != null && EF.Functions.ILike(r.Description, term))); }

        var joined = from r in query
                     join rq in db.Requesters.AsNoTracking() on r.RequesterId equals rq.UserId
                     where !rq.IsBlocked
                     select new { r, rq };

        var ordered = q.Sort switch
        {
            "reward" => joined.OrderByDescending(x => x.r.OfferedReward),
            "deadline" => joined.OrderBy(x => x.r.NeededBy == null).ThenBy(x => x.r.NeededBy),
            _ => joined.OrderByDescending(x => x.r.CreatedAt)
        };
        return await ordered.ToPagedAsync(x => ToDto(x.r, x.rq), q.Page, q.PageSize, ct);
    }

    public async Task<List<RequestDto>> MineAsync(Guid userId, CancellationToken ct)
    {
        var list = await db.Requests.AsNoTracking().Where(r => r.RequesterId == userId)
            .OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
        var me = await GetRequesterAsync(userId, ct);
        return list.Select(r => ToDto(r, me)).ToList();
    }

    public async Task PublishChangeAsync(DeliveryRequest request, CancellationToken ct = default)
    {
        await bus.Publish(request.ToEvent(), ct);
        stream.Enqueue(Topics.SearchIndex, $"request:{request.Id}", new SearchDocumentChanged(
            "request", request.Id.ToString(), request.Status is "Cancelled" or "Expired",
            System.Text.Json.JsonSerializer.Serialize(new
            {
                request.Title, request.Category, request.OriginCountry, request.OriginCity, request.DestinationCountry,
                request.DestinationCity, request.WeightKg, request.OfferedReward, request.Currency, request.Status
            }, StreamJson.Options),
            clock.GetUtcNow()));
    }

    /// <summary>Blocks prohibited goods up front and records the attempt as a fraud signal.</summary>
    private async Task GuardContentAsync(Guid userId, RequestBody body, CancellationToken ct)
    {
        var hit = ProhibitedItems.Find(body.Title, body.Description, body.ItemUrl);
        if (hit is null) return;

        fraud.Emit("request.prohibited_item", userId, data: new() { ["keyword"] = hit });
        await db.SaveChangesAsync(ct); // persist the signal even though the request is rejected
        throw AppException.Unprocessable("prohibited_item",
            $"Items matching '{hit}' cannot be shipped through the platform. See the prohibited items guide.");
    }

    private async Task EnsureImagesAsync(Guid ownerId, Guid[]? ids, CancellationToken ct)
    {
        if (ids is not { Length: > 0 }) return;
        var distinct = ids.Distinct().ToArray();
        var ok = await db.KnownFiles.CountAsync(f =>
            distinct.Contains(f.FileId) && f.OwnerId == ownerId && f.Purpose == FilePurposes.ItemImage && f.Status == FileStatuses.Clean, ct);
        if (ok != distinct.Length)
            throw AppException.BadRequest("invalid_file", "One of the images could not be found or has not passed security checks yet.");
    }

    private async Task<DeliveryRequest> RequireOwnedAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var r = await db.Requests.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Request", id);
        if (r.RequesterId != userId) throw AppException.Forbidden("This request belongs to another user.");
        return r;
    }

    private async Task<RequesterInfo> GetRequesterAsync(Guid userId, CancellationToken ct) =>
        await db.Requesters.AsNoTracking().SingleOrDefaultAsync(r => r.UserId == userId, ct)
        ?? new RequesterInfo { UserId = userId, DisplayName = "Member" };

    public static RequestDto ToDto(DeliveryRequest r, RequesterInfo rq) => new(
        r.Id, new RequesterSummary(rq.UserId, rq.DisplayName, rq.KycVerified, rq.TrustScore, rq.AverageRating, rq.RatingCount, rq.CompletedOrders),
        r.Title, r.Description, r.Category, r.OriginCountry, r.OriginCity, r.DestinationCountry, r.DestinationCity,
        r.ItemUrl, r.ItemPrice, r.WeightKg, r.OfferedReward, r.Currency, r.NeededBy, r.ImageFileIds, r.Status, r.CreatedAt);
}
