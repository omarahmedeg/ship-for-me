using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Orders.Domain;

namespace ShipForMe.Orders.Data;

public class OrdersDb(DbContextOptions<OrdersDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderEvent> OrderEvents => Set<OrderEvent>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Order>(e =>
        {
            e.ToTable("orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.StatusBeforeInterruption).HasMaxLength(20);
            e.Property(x => x.HandoverCodeProtected).HasMaxLength(500);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.Property(x => x.ItemPrice).HasPrecision(12, 2);
            e.Property(x => x.Reward).HasPrecision(12, 2);
            e.Property(x => x.WeightKg).HasPrecision(8, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Timeline).WithOne().HasForeignKey(t => t.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.OfferId).IsUnique();
            e.HasIndex(x => new { x.TravelerId, x.Status });
            e.HasIndex(x => new { x.RequesterId, x.Status });
            e.HasIndex(x => x.TripId);
            e.HasIndex(x => x.PaymentDeadline).HasFilter("\"Status\" = 'AwaitingPayment'");
            e.HasIndex(x => x.AutoConfirmAt).HasFilter("\"Status\" = 'Delivered'");
        });

        b.Entity<OrderEvent>(e =>
        {
            e.ToTable("order_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Type).HasMaxLength(40);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.OrderId, x.At });
        });

        b.AddMessagingTables();
    }
}
