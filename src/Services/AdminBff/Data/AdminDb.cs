using Microsoft.EntityFrameworkCore;
using ShipForMe.AdminBff.Domain;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.AdminBff.Data;

public class AdminDb(DbContextOptions<AdminDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<AuditRecord> Audit => Set<AuditRecord>();
    public DbSet<DailyMetric> Metrics => Set<DailyMetric>();
    public DbSet<FeatureFlag> Flags => Set<FeatureFlag>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AuditRecord>(e =>
        {
            e.ToTable("audit_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Service).HasMaxLength(30);
            e.Property(x => x.ActorRole).HasMaxLength(20);
            e.Property(x => x.Action).HasMaxLength(80);
            e.Property(x => x.EntityType).HasMaxLength(40);
            e.Property(x => x.EntityId).HasMaxLength(80);
            e.Property(x => x.DataJson).HasColumnType("jsonb");
            e.HasIndex(x => x.At).IsDescending();
            e.HasIndex(x => new { x.ActorId, x.At }).IsDescending(false, true);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => new { x.Action, x.At }).IsDescending(false, true);
        });

        b.Entity<DailyMetric>(e =>
        {
            e.ToTable("daily_metrics");
            e.HasKey(x => new { x.Day, x.Name, x.Currency });
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Amount).HasPrecision(16, 2);
        });

        b.Entity<FeatureFlag>(e =>
        {
            e.ToTable("feature_flags");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(300);
        });

        b.AddMessagingTables();
    }
}
