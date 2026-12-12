using FluentValidation;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Chat.Services;

namespace ShipForMe.Chat.Endpoints;

public class SendMessageValidator : AbstractValidator<SendMessageRequest>
{
    public SendMessageValidator()
    {
        RuleFor(x => x.Body).MaximumLength(2000);
    }
}

public static class ChatEndpoints
{
    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/chat").WithTags("Chat").RequireAuthorization();

        g.MapGet("/conversations", async (ICurrentUser user, ChatService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(user.RequiredUserId, ct)));

        g.MapGet("/unread-count", async (ICurrentUser user, ChatService s, CancellationToken ct) =>
            TypedResults.Ok(new { count = await s.TotalUnreadAsync(user.RequiredUserId, ct) }));

        g.MapGet("/conversations/{id:guid}/messages", async (Guid id, DateTimeOffset? before, int? limit, ICurrentUser user, ChatService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MessagesAsync(id, user.RequiredUserId, user.IsStaff, before, limit, ct)));

        // REST fallback for clients without a live connection (the hub is the primary path).
        g.MapPost("/conversations/{id:guid}/messages", async (Guid id, SendMessageRequest req, ICurrentUser user, ChatService s, CancellationToken ct) =>
            TypedResults.Ok(await s.SendAsync(user.RequiredUserId, id, req.Body, req.FileIds, ct))).WithValidation<SendMessageRequest>();

        g.MapPost("/conversations/{id:guid}/read", async (Guid id, ICurrentUser user, ChatService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });

        g.MapGet("/presence", async (Guid[] userIds, ChatService s) => TypedResults.Ok(await s.PresenceAsync(userIds)));

        var admin = app.MapGroup("/admin/chat").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/flagged", async (bool? reviewed, int? page, int? pageSize, ChatService s, CancellationToken ct) =>
            TypedResults.Ok(await s.FlaggedAsync(reviewed, page, pageSize, ct)));

        admin.MapPost("/flagged/{id:guid}/reviewed", async (Guid id, ICurrentUser user, ChatService s, CancellationToken ct) =>
        {
            await s.MarkReviewedAsync(id, user.RequiredUserId, ct);
            return TypedResults.NoContent();
        });
    }
}
