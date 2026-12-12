using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Fraud.Domain;

namespace ShipForMe.Fraud.Data;

public class FraudDb(DbContextOptions<FraudDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<RiskProfile> Profiles => Set<RiskProfile>();
    public DbSet<FraudAlert> Alerts => Set<FraudAlert>();
    public DbSet<BlockListEntry> BlockList => Set<BlockListEntry>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<RiskProfile>(e =>
        {
            e.ToTable("risk_profiles");
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.Score);
        });

        b.Entity<FraudAlert>(e =>
        {
            e.ToTable("fraud_alerts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Rule).HasMaxLength(60);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Details).HasMaxLength(1000);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.HasIndex(x => new { x.Status, x.Severity, x.CreatedAt });
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.OrderId);
        });

        b.Entity<BlockListEntry>(e =>
        {
            e.ToTable("block_list");
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.Value).HasMaxLength(100);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasIndex(x => new { x.Kind, x.Value }).IsUnique();
        });

        b.AddMessagingTables();
    }
}
