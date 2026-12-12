using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Matching.Domain;

namespace ShipForMe.Matching.Data;

public class MatchingDb(DbContextOptions<MatchingDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferRevision> OfferRevisions => Set<OfferRevision>();
    public DbSet<TripSnapshot> Trips => Set<TripSnapshot>();
    public DbSet<RequestSnapshot> Requests => Set<RequestSnapshot>();
    public DbSet<UserTrust> UserTrust => Set<UserTrust>();
    public DbSet<UserBlockEdge> BlockEdges => Set<UserBlockEdge>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Offer>(e =>
        {
            e.ToTable("offers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reward).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Message).HasMaxLength(500);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Revisions).WithOne().HasForeignKey(r => r.OfferId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TravelerId, x.Status });
            e.HasIndex(x => new { x.RequesterId, x.Status });
            e.HasIndex(x => new { x.RequestId, x.Status });
            e.HasIndex(x => new { x.TripId, x.Status });
            e.HasIndex(x => x.ExpiresAt).HasFilter("\"Status\" = 'Pending'");
            // Only one live negotiation per (trip, request) pair.
            e.HasIndex(x => new { x.TripId, x.RequestId }).IsUnique().HasFilter("\"Status\" = 'Pending'");
        });

        b.Entity<OfferRevision>(e =>
        {
            e.ToTable("offer_revisions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever(); // client-assigned: new children of a tracked offer must be inserted, not updated
            e.Property(x => x.Reward).HasPrecision(12, 2);
            e.Property(x => x.Message).HasMaxLength(500);
            e.HasIndex(x => new { x.OfferId, x.Number }).IsUnique();
        });

        b.Entity<TripSnapshot>(e =>
        {
            e.ToTable("trip_snapshots");
            e.HasKey(x => x.TripId);
            e.Property(x => x.OriginCountry).HasMaxLength(2);
            e.Property(x => x.DestinationCountry).HasMaxLength(2);
            e.Property(x => x.OriginCity).HasMaxLength(100);
            e.Property(x => x.DestinationCity).HasMaxLength(100);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.AvailableKg).HasPrecision(8, 2);
            e.Property(x => x.PricePerKg).HasPrecision(10, 2);
            e.HasIndex(x => new { x.Status, x.OriginCountry, x.DestinationCountry });
        });

        b.Entity<RequestSnapshot>(e =>
        {
            e.ToTable("request_snapshots");
            e.HasKey(x => x.RequestId);
            e.Property(x => x.Title).HasMaxLength(150);
            e.Property(x => x.OriginCountry).HasMaxLength(2);
            e.Property(x => x.DestinationCountry).HasMaxLength(2);
            e.Property(x => x.OriginCity).HasMaxLength(100);
            e.Property(x => x.DestinationCity).HasMaxLength(100);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.WeightKg).HasPrecision(8, 2);
            e.Property(x => x.ItemPrice).HasPrecision(12, 2);
            e.Property(x => x.OfferedReward).HasPrecision(12, 2);
            e.HasIndex(x => new { x.Status, x.OriginCountry, x.DestinationCountry });
        });

        b.Entity<UserTrust>(e => { e.ToTable("user_trust"); e.HasKey(x => x.UserId); });
        b.Entity<UserBlockEdge>(e => { e.ToTable("block_edges"); e.HasKey(x => new { x.UserId, x.OtherUserId }); });

        b.AddMessagingTables();
    }
}
