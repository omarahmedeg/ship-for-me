using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Disputes.Domain;

namespace ShipForMe.Disputes.Data;

public class DisputesDb(DbContextOptions<DisputesDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Dispute> Disputes => Set<Dispute>();
    public DbSet<DisputeMessage> Messages => Set<DisputeMessage>();
    public DbSet<OrderSnapshot> Orders => Set<OrderSnapshot>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Dispute>(e =>
        {
            e.ToTable("disputes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(40);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.MaxRefundable).HasPrecision(12, 2);
            e.Property(x => x.RefundAmount).HasPrecision(12, 2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.Resolution).HasMaxLength(30);
            e.Property(x => x.ResolutionNote).HasMaxLength(2000);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Messages).WithOne().HasForeignKey(m => m.DisputeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.OrderId).IsUnique().HasFilter("\"Status\" <> 'Resolved'"); // one live dispute per order
            e.HasIndex(x => new { x.Status, x.ResponseDueAt });
            e.HasIndex(x => x.TravelerId);
            e.HasIndex(x => x.RequesterId);
        });

        b.Entity<DisputeMessage>(e =>
        {
            e.ToTable("dispute_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.FileIds).HasColumnType("uuid[]");
            e.HasIndex(x => new { x.DisputeId, x.CreatedAt });
        });

        b.Entity<OrderSnapshot>(e =>
        {
            e.ToTable("order_snapshots");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.ItemPrice).HasPrecision(12, 2);
            e.Property(x => x.Reward).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.AddMessagingTables();
    }
}
