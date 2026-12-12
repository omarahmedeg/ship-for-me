using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Disputes.Services;

namespace ShipForMe.Disputes.Endpoints;

public static class DisputeEndpoints
{
    public static void MapDisputeEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/disputes").WithTags("Disputes").RequireAuthorization();

        g.MapPost("/", async (OpenDisputeRequest req, ICurrentUser user, DisputeService s, CancellationToken ct) =>
        {
            var d = await s.OpenAsync(user.RequiredUserId, req, ct);
            return TypedResults.Created($"/disputes/{d.Id}", d);
        }).WithValidation<OpenDisputeRequest>();

        g.MapGet("/mine", async (string? status, int? page, int? pageSize, ICurrentUser user, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MineAsync(user.RequiredUserId, status, page, pageSize, ct)));

        g.MapGet("/{id:guid}", async (Guid id, ICurrentUser user, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        g.MapPost("/{id:guid}/messages", async (Guid id, PostMessageRequest req, ICurrentUser user, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.PostMessageAsync(id, user.RequiredUserId, user.IsStaff, req, ct))).WithValidation<PostMessageRequest>();

        var admin = app.MapGroup("/admin/disputes").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/", async (string? status, bool? overdue, Guid? assignedTo, int? page, int? pageSize, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AdminListAsync(status, overdue, assignedTo, page, pageSize, ct)));

        admin.MapPost("/{id:guid}/assign", async (Guid id, ICurrentUser user, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AssignAsync(id, user.RequiredUserId, ct)));

        admin.MapPost("/{id:guid}/resolve", async (Guid id, ResolveDisputeRequest req, ICurrentUser user, DisputeService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ResolveAsync(id, user.RequiredUserId, req, ct))).WithValidation<ResolveDisputeRequest>();
    }
}
