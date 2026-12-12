using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Chat.Data;
using ShipForMe.Chat.Domain;
using ShipForMe.Chat.Hubs;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Contracts.Streams;
using ShipForMe.Contracts.Trust;
using StackExchange.Redis;

namespace ShipForMe.Chat.Services;

public record MessageDto(Guid Id, Guid ConversationId, Guid SenderId, string Body, Guid[] FileIds, DateTimeOffset SentAt);
public record ConversationDto(
    Guid Id, Guid PeerId, string PeerName, bool PeerOnline, Guid TripId, Guid RequestId, Guid? OfferId, Guid? OrderId,
    string? LastMessagePreview, DateTimeOffset LastMessageAt, int Unread, bool ReadOnly, bool PaymentSecured);
public record SendMessageRequest(string Body, Guid[]? FileIds);

public interface IPresence
{
    Task TouchAsync(Guid userId);
    Task<HashSet<Guid>> OnlineAsync(IEnumerable<Guid> userIds);
}

public sealed class RedisPresence(IConnectionMultiplexer redis) : IPresence
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(75);
    private static string Key(Guid id) => $"presence:{id:N}";

    public Task TouchAsync(Guid userId) => redis.GetDatabase().StringSetAsync(Key(userId), "1", Ttl);

    public async Task<HashSet<Guid>> OnlineAsync(IEnumerable<Guid> userIds)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var db = redis.GetDatabase();
        var results = await Task.WhenAll(ids.Select(id => db.KeyExistsAsync(Key(id))));
        return ids.Where((_, i) => results[i]).ToHashSet();
    }
}

public sealed class ChatService(
    ChatDb db, IHubContext<ChatHub> hub, IRateLimiter limiter, IPublishEndpoint bus, IPresence presence, IConnectionMultiplexer redis,
    IStreamOutbox stream, IAuditLog audit, IFraudSignals fraud, TimeProvider clock)
{
    private const int MaxBody = 2000;

    // ---------------------------------------------------------------- send

    public async Task<MessageDto> SendAsync(Guid userId, Guid conversationId, string body, Guid[]? fileIds, CancellationToken ct)
    {
        body = (body ?? "").Trim();
        if (body.Length == 0 && (fileIds is null || fileIds.Length == 0)) throw AppException.BadRequest("empty_message", "Write a message first.");
        if (body.Length > MaxBody) throw AppException.BadRequest("message_too_long", $"Messages are limited to {MaxBody} characters.");
        if (fileIds is { Length: > 5 }) throw AppException.BadRequest("too_many_files", "At most 5 attachments per message.");

        var conv = await LoadAsync(conversationId, userId, ct);
        var now = clock.GetUtcNow();
        if (conv.IsReadOnly(now)) throw AppException.Conflict("conversation_closed", "This conversation is closed.");

        var peer = conv.PeerOf(userId);
        if (await db.BlockedUsers.AnyAsync(b => b.UserId == userId, ct))
            throw AppException.Forbidden("Your account cannot send messages.");
        if (await db.BlockedUsers.AnyAsync(b => b.UserId == peer, ct) ||
            await db.BlockEdges.AnyAsync(e => (e.UserId == userId && e.OtherUserId == peer) || (e.UserId == peer && e.OtherUserId == userId), ct))
            throw AppException.Forbidden("You cannot message this user.");

        var rate = await limiter.TryAcquireAsync($"chat:{userId}", 30, TimeSpan.FromMinutes(1));
        if (!rate.Allowed) throw AppException.TooManyRequests("You are sending messages too quickly.");

        await ModerateAsync(conv, userId, body, now, ct);

        var message = new ChatMessage { ConversationId = conv.Id, SenderId = userId, Body = body, FileIds = fileIds ?? [], SentAt = now };
        db.Messages.Add(message);
        conv.Touch(now, Preview(body, fileIds));
        conv.MarkRead(userId, now); // the sender has obviously seen everything up to their own message

        stream.Enqueue(Topics.ChatMessages, conv.Id.ToString(), new ChatMessageArchived(conv.Id, message.Id, userId, body, false, now));
        await db.SaveChangesAsync(ct);

        var dto = new MessageDto(message.Id, conv.Id, userId, body, message.FileIds, now);
        await hub.Clients.Users(userId.ToString(), peer.ToString()).SendAsync("message", dto, ct);
        await NotifyIfOfflineAsync(conv, userId, peer, body, ct);
        return dto;
    }

    /// <summary>
    /// Until the order is paid, contact details and off-platform payment talk are blocked: moving a deal off the
    /// platform removes the buyer protection and the escrow. After payment only links stay blocked.
    /// </summary>
    private async Task ModerateAsync(Conversation conv, Guid userId, string body, DateTimeOffset now, CancellationToken ct)
    {
        var leak = ContactInfoDetector.Inspect(body);
        if (!leak.IsLeak) return;

        var blocked = leak.Kind is LeakKind.Link or LeakKind.PaymentDetails || !conv.PaymentSecured;
        if (!blocked) return;

        db.Flagged.Add(new FlaggedMessage { ConversationId = conv.Id, SenderId = userId, Body = body, Reason = leak.Kind.ToString(), At = now });
        fraud.Emit(FraudSignalTypes.ChatFlagged, userId, null, new() { ["conversationId"] = conv.Id.ToString(), ["kind"] = leak.Kind.ToString() });
        await bus.Publish(new ChatMessageFlagged(conv.Id, Guid.Empty, userId, leak.Kind.ToString()), ct);
        await bus.Publish(new NotificationRequested(userId, "chat.flagged"), ct);
        await db.SaveChangesAsync(ct);

        throw AppException.Unprocessable("contact_info_blocked",
            "For your protection, keep contact details and payments on Ship For Me. Messages with phone numbers, emails, links or outside payment talk can't be sent.");
    }

    /// <summary>Email the peer about a message only if they are offline, and at most once per 10 minutes per conversation.</summary>
    private async Task NotifyIfOfflineAsync(Conversation conv, Guid senderId, Guid peerId, string body, CancellationToken ct)
    {
        try
        {
            if ((await presence.OnlineAsync([peerId])).Contains(peerId)) return;
            var first = await redis.GetDatabase().StringSetAsync($"chatnotify:{conv.Id:N}:{peerId:N}", "1", TimeSpan.FromMinutes(10), When.NotExists);
            if (!first) return;

            var sender = await db.Names.AsNoTracking().Where(n => n.UserId == senderId).Select(n => n.DisplayName).SingleOrDefaultAsync(ct) ?? "Someone";
            await bus.Publish(new NotificationRequested(peerId, "chat.message", new()
            {
                ["sender"] = sender,
                ["preview"] = body.Length > 80 ? body[..80] + "…" : body,
                ["conversationId"] = conv.Id.ToString()
            }), ct);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // A failed courtesy notification must never fail a delivered message.
        }
    }

    // ---------------------------------------------------------------- read side

    public async Task<IReadOnlyList<ConversationDto>> ListAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var convs = await db.Conversations.AsNoTracking()
            .Where(c => c.TravelerId == userId || c.RequesterId == userId)
            .OrderByDescending(c => c.LastMessageAt).Take(100).ToListAsync(ct);

        var ids = convs.Select(c => c.Id).ToList();
        var unread = new Dictionary<Guid, int>();
        foreach (var c in convs)
        {
            var since = c.LastReadAt(userId);
            unread[c.Id] = await db.Messages.CountAsync(m => m.ConversationId == c.Id && m.SenderId != userId && m.SentAt > since, ct);
        }

        var peers = convs.Select(c => c.PeerOf(userId)).Distinct().ToList();
        var names = await db.Names.AsNoTracking().Where(n => peers.Contains(n.UserId)).ToDictionaryAsync(n => n.UserId, n => n.DisplayName, ct);
        var online = await presence.OnlineAsync(peers);

        return convs.Select(c =>
        {
            var peer = c.PeerOf(userId);
            return new ConversationDto(c.Id, peer, names.GetValueOrDefault(peer, "Member"), online.Contains(peer), c.TripId, c.RequestId,
                c.OfferId, c.OrderId, c.LastMessagePreview, c.LastMessageAt, unread[c.Id], c.IsReadOnly(now), c.PaymentSecured);
        }).ToList();
    }

    public async Task<int> TotalUnreadAsync(Guid userId, CancellationToken ct)
    {
        var convs = await db.Conversations.AsNoTracking().Where(c => c.TravelerId == userId || c.RequesterId == userId).ToListAsync(ct);
        var total = 0;
        foreach (var c in convs)
        {
            var since = c.LastReadAt(userId);
            total += await db.Messages.CountAsync(m => m.ConversationId == c.Id && m.SenderId != userId && m.SentAt > since, ct);
        }
        return total;
    }

    public async Task<IReadOnlyList<MessageDto>> MessagesAsync(Guid conversationId, Guid userId, bool isStaff, DateTimeOffset? before, int? limit, CancellationToken ct)
    {
        var conv = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == conversationId, ct)
                   ?? throw AppException.NotFound("Conversation", conversationId);
        if (!isStaff && !conv.IsParticipant(userId)) throw AppException.NotFound("Conversation", conversationId);
        if (isStaff && !conv.IsParticipant(userId))
            audit.Record("chat.viewed", "conversation", conversationId.ToString(), actorId: userId);

        var take = Math.Clamp(limit ?? 50, 1, 100);
        var query = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId);
        if (before is { } b) query = query.Where(m => m.SentAt < b);

        var page = await query.OrderByDescending(m => m.SentAt).Take(take).ToListAsync(ct);
        if (isStaff) await db.SaveChangesAsync(ct);
        page.Reverse();
        return page.Select(m => new MessageDto(m.Id, m.ConversationId, m.SenderId, m.Body, m.FileIds, m.SentAt)).ToList();
    }

    public async Task MarkReadAsync(Guid conversationId, Guid userId, CancellationToken ct)
    {
        var conv = await LoadAsync(conversationId, userId, ct);
        var now = clock.GetUtcNow();
        conv.MarkRead(userId, now);
        await db.SaveChangesAsync(ct);
        await hub.Clients.User(conv.PeerOf(userId).ToString()).SendAsync("read", new { conversationId, userId, at = now }, ct);
    }

    public async Task<Guid> PeerForTypingAsync(Guid conversationId, Guid userId, CancellationToken ct)
    {
        var rate = await limiter.TryAcquireAsync($"typing:{userId}", 20, TimeSpan.FromSeconds(10));
        if (!rate.Allowed) throw AppException.TooManyRequests();
        var conv = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == conversationId, ct)
                   ?? throw AppException.NotFound("Conversation", conversationId);
        if (!conv.IsParticipant(userId)) throw AppException.NotFound("Conversation", conversationId);
        return conv.PeerOf(userId);
    }

    public async Task<Dictionary<Guid, bool>> PresenceAsync(IEnumerable<Guid> userIds)
    {
        var ids = userIds.Distinct().Take(50).ToList();
        var online = await presence.OnlineAsync(ids);
        return ids.ToDictionary(i => i, online.Contains);
    }

    // ---------------------------------------------------------------- moderation (staff)

    public async Task<PagedResult<FlaggedMessage>> FlaggedAsync(bool? reviewed, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Flagged.AsNoTracking().AsQueryable();
        if (reviewed is { } r) query = query.Where(f => f.Reviewed == r);
        return await query.OrderByDescending(f => f.At).ToPagedAsync(page, pageSize, ct);
    }

    public async Task MarkReviewedAsync(Guid id, Guid staffId, CancellationToken ct)
    {
        var f = await db.Flagged.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Flagged message", id);
        f.Reviewed = true;
        audit.Record("chat.flag_reviewed", "flagged_message", id.ToString(), actorId: staffId);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Conversation> LoadAsync(Guid conversationId, Guid userId, CancellationToken ct)
    {
        var conv = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId, ct)
                   ?? throw AppException.NotFound("Conversation", conversationId);
        if (!conv.IsParticipant(userId)) throw AppException.NotFound("Conversation", conversationId);
        return conv;
    }

    private static string Preview(string body, Guid[]? files)
    {
        var text = body.Length > 100 ? body[..100] : body;
        return text.Length == 0 && files is { Length: > 0 } ? "📎" : text;
    }
}
