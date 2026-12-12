using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Profiles.Domain;

namespace ShipForMe.Profiles.Data;

public class ProfilesDb(DbContextOptions<ProfilesDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<KycSubmission> KycSubmissions => Set<KycSubmission>();
    public DbSet<KnownFile> KnownFiles => Set<KnownFile>();
    public DbSet<UserBlockEntry> UserBlocks => Set<UserBlockEntry>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Profile>(e =>
        {
            e.ToTable("profiles");
            e.HasKey(x => x.UserId);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.Locale).HasMaxLength(10);
            e.Property(x => x.Bio).HasMaxLength(1000);
            e.Property(x => x.Country).HasMaxLength(2);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.KycStatus).HasConversion<string>().HasMaxLength(20);
            e.Ignore(x => x.AverageRating);
            e.Ignore(x => x.KycVerified);
            e.HasIndex(x => x.KycStatus);
        });

        b.Entity<KycSubmission>(e =>
        {
            e.ToTable("kyc_submissions");
            e.HasKey(x => x.Id);
            e.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CountryOfIssue).HasMaxLength(2);
            e.Property(x => x.DocumentNumberLast4).HasMaxLength(4);
            e.Property(x => x.DocumentNumberHash).HasMaxLength(64);
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.HasIndex(x => new { x.Status, x.SubmittedAt });
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.DocumentNumberHash);
        });

        b.Entity<KnownFile>(e =>
        {
            e.ToTable("known_files");
            e.HasKey(x => x.FileId);
            e.Property(x => x.Purpose).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.Entity<UserBlockEntry>(e =>
        {
            e.ToTable("user_blocks");
            e.HasKey(x => new { x.UserId, x.BlockedUserId });
        });

        b.AddMessagingTables();
    }
}
