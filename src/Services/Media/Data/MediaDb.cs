using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Media.Domain;

namespace ShipForMe.Media.Data;

public class MediaDb(DbContextOptions<MediaDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<FileGrant> Grants => Set<FileGrant>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<StoredFile>(e =>
        {
            e.ToTable("files");
            e.HasKey(x => x.Id);
            e.Property(x => x.Purpose).HasMaxLength(30);
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(80);
            e.Property(x => x.Key).HasMaxLength(300);
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.RejectReason).HasMaxLength(200);
            e.Ignore(x => x.PublicStatus);
            e.HasIndex(x => new { x.OwnerId, x.Purpose });
            e.HasIndex(x => x.State);
            e.HasIndex(x => x.Key).IsUnique();
        });

        b.Entity<FileGrant>(e =>
        {
            e.ToTable("file_grants");
            e.HasKey(x => new { x.FileId, x.UserId });
            e.HasIndex(x => x.UserId);
        });

        b.AddMessagingTables();
    }
}
