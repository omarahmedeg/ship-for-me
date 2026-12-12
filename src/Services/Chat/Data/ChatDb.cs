using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Chat.Domain;

namespace ShipForMe.Chat.Data;

public class ChatDb(DbContextOptions<ChatDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ChatMessage> Messages => Set<ChatMessage>();
    public DbSet<FlaggedMessage> Flagged => Set<FlaggedMessage>();
    public DbSet<UserName> Names => Set<UserName>();
    public DbSet<BlockedUser> BlockedUsers => Set<BlockedUser>();
    public DbSet<BlockEdge> BlockEdges => Set<BlockEdge>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Conversation>(e =>
        {
            e.ToTable("conversations");
            e.HasKey(x => x.Id);
            e.Property(x => x.LastMessagePreview).HasMaxLength(120);
            e.HasIndex(x => new { x.TripId, x.RequestId }).IsUnique();
            e.HasIndex(x => x.OfferId);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => new { x.TravelerId, x.LastMessageAt }).IsDescending(false, true);
            e.HasIndex(x => new { x.RequesterId, x.LastMessageAt }).IsDescending(false, true);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.ToTable("messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Body).HasMaxLength(2000);
            e.Property(x => x.FileIds).HasColumnType("uuid[]");
            e.HasIndex(x => new { x.ConversationId, x.SentAt });
        });

        b.Entity<FlaggedMessage>(e =>
        {
            e.ToTable("flagged_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Body).HasMaxLength(2000);
            e.Property(x => x.Reason).HasMaxLength(40);
            e.HasIndex(x => new { x.Reviewed, x.At });
            e.HasIndex(x => x.SenderId);
        });

        b.Entity<UserName>(e =>
        {
            e.ToTable("user_names");
            e.HasKey(x => x.UserId);
            e.Property(x => x.DisplayName).HasMaxLength(100);
        });

        b.Entity<BlockedUser>(e => { e.ToTable("blocked_users"); e.HasKey(x => x.UserId); });
        b.Entity<BlockEdge>(e => { e.ToTable("block_edges"); e.HasKey(x => new { x.UserId, x.OtherUserId }); });

        b.AddMessagingTables();
    }
}
