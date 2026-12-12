using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Media.Services;

namespace ShipForMe.Media.Endpoints;

public static class MediaEndpoints
{
    public static void MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/files").WithTags("Files").RequireAuthorization();

        g.MapPost("/upload-url", async (UploadUrlRequest req, ICurrentUser user, MediaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CreateUploadAsync(user.RequiredUserId, req, ct))).WithValidation<UploadUrlRequest>();

        g.MapPost("/{id:guid}/complete", async (Guid id, ICurrentUser user, MediaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CompleteAsync(id, user.RequiredUserId, ct)));

        g.MapGet("/{id:guid}", async (Guid id, ICurrentUser user, MediaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        g.MapGet("/{id:guid}/download-url", async (Guid id, ICurrentUser user, MediaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.DownloadUrlAsync(id, user.RequiredUserId, user.IsStaff, ct)));

        g.MapPost("/{id:guid}/share", async (Guid id, ShareRequest req, ICurrentUser user, MediaService s, CancellationToken ct) =>
        {
            await s.ShareAsync(id, user.RequiredUserId, req.UserIds, ct);
            return TypedResults.NoContent();
        }).WithValidation<ShareRequest>();

        g.MapDelete("/{id:guid}", async (Guid id, ICurrentUser user, MediaService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, user.RequiredUserId, user.IsStaff, ct);
            return TypedResults.NoContent();
        });
    }
}
