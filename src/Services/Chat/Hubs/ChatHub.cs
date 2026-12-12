using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Chat.Services;

namespace ShipForMe.Chat.Hubs;

/// <summary>
/// Real-time messaging. Every method re-checks participation on the server; the hub trusts nothing the client says.
/// Business-rule failures are returned to the caller as <see cref="HubException"/> with a stable "code: message" text.
/// </summary>
[Authorize]
public sealed class ChatHub(ChatService chat, IPresence presence) : Hub
{
    private Guid UserId => Guid.Parse(Context.UserIdentifier ?? throw new HubException("unauthorized: Sign in first."));

    public override async Task OnConnectedAsync()
    {
        await presence.TouchAsync(UserId);
        await base.OnConnectedAsync();
    }

    public Task Ping() => presence.TouchAsync(UserId);

    public async Task<MessageDto> Send(Guid conversationId, string body, Guid[]? fileIds)
    {
        await presence.TouchAsync(UserId);
        return await Guard(() => chat.SendAsync(UserId, conversationId, body, fileIds, Context.ConnectionAborted));
    }

    public async Task Typing(Guid conversationId)
    {
        var peer = await Guard(() => chat.PeerForTypingAsync(conversationId, UserId, Context.ConnectionAborted));
        await Clients.User(peer.ToString()).SendAsync("typing", new { conversationId, userId = UserId });
    }

    public async Task MarkRead(Guid conversationId)
    {
        await presence.TouchAsync(UserId);
        await Guard(async () => { await chat.MarkReadAsync(conversationId, UserId, Context.ConnectionAborted); return true; });
    }

    private static async Task<T> Guard<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (AppException ex)
        {
            throw new HubException($"{ex.Code}: {ex.Message}");
        }
    }
}
