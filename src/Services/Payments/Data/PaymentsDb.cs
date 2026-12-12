using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Payments.Domain;

namespace ShipForMe.Payments.Data;

public class PaymentsDb(DbContextOptions<PaymentsDb> options) : DbContext(options), IHasStreamOutbox
{
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<LedgerTransaction> LedgerTransactions => Set<LedgerTransaction>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Payout> Payouts => Set<Payout>();
    public DbSet<UserRisk> UserRisks => Set<UserRisk>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<StreamOutboxMessage> StreamOutbox => Set<StreamOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Payment>(e =>
        {
            e.ToTable("payments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Provider).HasMaxLength(20);
            e.Property(x => x.ProviderPaymentId).HasMaxLength(100);
            e.Property(x => x.ClientSecret).HasMaxLength(200);
            e.Property(x => x.LastError).HasMaxLength(300);
            foreach (var p in new[] { nameof(Payment.ItemPrice), nameof(Payment.Reward), nameof(Payment.ServiceFee), nameof(Payment.TravelerCommission), nameof(Payment.RefundedAmount) })
                e.Property(p).HasPrecision(12, 2);
            e.Ignore(x => x.Total);
            e.Ignore(x => x.TravelerNet);
            e.Ignore(x => x.PlatformRevenue);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.ProviderPaymentId).IsUnique().HasFilter("\"ProviderPaymentId\" IS NOT NULL");
            e.HasIndex(x => new { x.RequesterId, x.Status });
            e.HasIndex(x => new { x.TravelerId, x.Status });
        });

        b.Entity<LedgerTransaction>(e =>
        {
            e.ToTable("ledger_transactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Reference).HasMaxLength(120);
            e.Property(x => x.Type).HasMaxLength(40);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Reference).IsUnique();
            e.HasIndex(x => x.OrderId);
        });

        b.Entity<LedgerEntry>(e =>
        {
            e.ToTable("ledger_entries");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Account).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => new { x.Account, x.Currency });
        });

        b.Entity<Payout>(e =>
        {
            e.ToTable("payouts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Method).HasMaxLength(30);
            e.Property(x => x.DestinationProtected).HasMaxLength(1000);
            e.Property(x => x.DestinationHint).HasMaxLength(30);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.ExternalReference).HasMaxLength(120);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.UserId, x.Status });
            e.HasIndex(x => x.Status);
        });

        b.Entity<UserRisk>(e =>
        {
            e.ToTable("user_risk");
            e.HasKey(x => x.UserId);
        });

        b.Entity<WebhookEvent>(e =>
        {
            e.ToTable("webhook_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(100);
            e.Property(x => x.Type).HasMaxLength(100);
        });

        b.AddMessagingTables();
    }
}
