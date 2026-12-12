using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Requests.Domain;

namespace ShipForMe.Requests.Data;

public class RequestsDb(DbContextOptions<RequestsDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<DeliveryRequest> Requests => Set<DeliveryRequest>();
    public DbSet<RequesterInfo> Requesters => Set<RequesterInfo>();
    public DbSet<KnownFile> KnownFiles => Set<KnownFile>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<DeliveryRequest>(e =>
        {
            e.ToTable("requests");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(150);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Category).HasMaxLength(30);
            e.Property(x => x.OriginCountry).HasMaxLength(2);
            e.Property(x => x.DestinationCountry).HasMaxLength(2);
            e.Property(x => x.OriginCity).HasMaxLength(100);
            e.Property(x => x.DestinationCity).HasMaxLength(100);
            e.Property(x => x.ItemUrl).HasMaxLength(500);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.ItemPrice).HasPrecision(12, 2);
            e.Property(x => x.WeightKg).HasPrecision(8, 2);
            e.Property(x => x.OfferedReward).HasPrecision(12, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.Status, x.OriginCountry, x.DestinationCountry, x.CreatedAt });
            e.HasIndex(x => x.RequesterId);
        });

        b.Entity<RequesterInfo>(e =>
        {
            e.ToTable("requesters");
            e.HasKey(x => x.UserId);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.AverageRating).HasPrecision(3, 2);
        });

        b.Entity<KnownFile>(e =>
        {
            e.ToTable("known_files");
            e.HasKey(x => x.FileId);
            e.Property(x => x.Purpose).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.AddMessagingTables();
    }
}
