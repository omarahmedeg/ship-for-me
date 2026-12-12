using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Reviews.Domain;

namespace ShipForMe.Reviews.Data;

public class ReviewsDb(DbContextOptions<ReviewsDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<OrderInfo> Orders => Set<OrderInfo>();
    public DbSet<UserName> Names => Set<UserName>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Review>(e =>
        {
            e.ToTable("reviews");
            e.HasKey(x => x.Id);
            e.Property(x => x.RevieweeRole).HasMaxLength(10);
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.HasIndex(x => new { x.OrderId, x.ReviewerId }).IsUnique();
            e.HasIndex(x => new { x.RevieweeId, x.CreatedAt });
            e.ToTable(t => t.HasCheckConstraint("ck_reviews_rating", "\"Rating\" BETWEEN 1 AND 5"));
        });

        b.Entity<OrderInfo>(e =>
        {
            e.ToTable("order_info");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.Entity<UserName>(e =>
        {
            e.ToTable("user_names");
            e.HasKey(x => x.UserId);
            e.Property(x => x.DisplayName).HasMaxLength(100);
        });

        b.AddMessagingTables();
    }
}
