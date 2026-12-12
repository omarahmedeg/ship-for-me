using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Trips.Domain;

namespace ShipForMe.Trips.Data;

public class TripsDb(DbContextOptions<TripsDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<CapacityReservation> Reservations => Set<CapacityReservation>();
    public DbSet<TravelerInfo> Travelers => Set<TravelerInfo>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Trip>(e =>
        {
            e.ToTable("trips");
            e.HasKey(x => x.Id);
            e.Property(x => x.OriginCountry).HasMaxLength(2);
            e.Property(x => x.DestinationCountry).HasMaxLength(2);
            e.Property(x => x.OriginCity).HasMaxLength(100);
            e.Property(x => x.DestinationCity).HasMaxLength(100);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.TotalCapacityKg).HasPrecision(8, 2);
            e.Property(x => x.AvailableKg).HasPrecision(8, 2);
            e.Property(x => x.PricePerKg).HasPrecision(10, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.Status, x.OriginCountry, x.DestinationCountry, x.DepartureAt });
            e.HasIndex(x => x.TravelerId);
            e.HasIndex(x => x.DepartureAt);
        });

        b.Entity<CapacityReservation>(e =>
        {
            e.ToTable("capacity_reservations");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.Kg).HasPrecision(8, 2);
            e.HasIndex(x => x.TripId);
        });

        b.Entity<TravelerInfo>(e =>
        {
            e.ToTable("travelers");
            e.HasKey(x => x.UserId);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.AverageRating).HasPrecision(3, 2);
        });

        b.AddMessagingTables();
    }
}
