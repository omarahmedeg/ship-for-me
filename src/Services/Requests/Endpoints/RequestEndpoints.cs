using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Requests.Contracts;
using ShipForMe.Requests.Data;
using ShipForMe.Requests.Domain;
using ShipForMe.Requests.Services;

namespace ShipForMe.Requests.Endpoints;

public static class RequestEndpoints
{
    public static void MapRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/requests").WithTags("Requests");

        group.MapGet("/", async ([AsParameters] RequestSearchQuery query, RequestService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SearchAsync(query, ct))).AllowAnonymous();

        group.MapGet("/{id:guid}", async (Guid id, RequestService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(id, ct))).AllowAnonymous();

        group.MapGet("/mine", async (ICurrentUser user, RequestService service, CancellationToken ct) =>
            TypedResults.Ok(await service.MineAsync(user.RequiredUserId, ct))).RequireAuthorization();

        group.MapPost("/", async (RequestBody body, ICurrentUser user, RequestService service, CancellationToken ct) =>
        {
            var created = await service.CreateAsync(user.RequiredUserId, body, ct);
            return TypedResults.Created($"/requests/{created.Id}", created);
        }).WithValidation<RequestBody>().RequireAuthorization();

        group.MapPut("/{id:guid}", async (Guid id, RequestBody body, ICurrentUser user, RequestService service, CancellationToken ct) =>
            TypedResults.Ok(await service.UpdateAsync(id, user.RequiredUserId, body, ct)))
            .WithValidation<RequestBody>().RequireAuthorization();

        group.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentUser user, RequestService service, CancellationToken ct) =>
        {
            await service.CancelAsync(id, user.RequiredUserId, isStaff: false, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization();

        var admin = app.MapGroup("/admin/requests").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, int? page, int? pageSize, RequestsDb db, CancellationToken ct) =>
        {
            var query = from r in db.Requests.AsNoTracking()
                        join rq in db.Requesters.AsNoTracking() on r.RequesterId equals rq.UserId into rqs
                        from rq in rqs.DefaultIfEmpty()
                        select new { r, rq };
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.r.Status == status);
            return TypedResults.Ok(await query.OrderByDescending(x => x.r.CreatedAt)
                .ToPagedAsync(x => RequestService.ToDto(x.r, x.rq ?? new RequesterInfo { UserId = x.r.RequesterId, DisplayName = "Member" }), page, pageSize, ct));
        });

        admin.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentUser user, RequestService service, CancellationToken ct) =>
        {
            await service.CancelAsync(id, user.RequiredUserId, isStaff: true, ct);
            return TypedResults.NoContent();
        });
    }
}
