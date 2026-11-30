using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<CargoFile> Files => Set<CargoFile>();
    public DbSet<BillOfLading> BillsOfLading => Set<BillOfLading>();
    public DbSet<ReleaseOrder> ReleaseOrders => Set<ReleaseOrder>();
    public DbSet<WeighbridgeTicket> Tickets => Set<WeighbridgeTicket>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<CargoDocument> Documents => Set<CargoDocument>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<JournalEntry> Journals => Set<JournalEntry>();
    public DbSet<ReimbursableCost> Reimbursables => Set<ReimbursableCost>();
    public DbSet<VesselCost> VesselCosts => Set<VesselCost>();
    public DbSet<Tariff> Tariffs => Set<Tariff>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 3);
        // timestamptz stores UTC; terminal-time (UTC+3) values are normalised on write.
        b.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        b.Properties<DateTimeOffset?>().HaveConversion<UtcDateTimeOffsetConverter>();
        b.Properties<TicketDirection>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<TicketStatus>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<MovementKind>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<InvoiceKind>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<AdvanceBasis>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<JournalSide>().HaveConversion<string>().HaveMaxLength(4);
        b.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        foreach (var (name, start) in Sequences.All)
            m.HasSequence<long>(name).StartsAt(start);

        m.Entity<CargoFile>(e =>
        {
            e.HasKey(x => x.FileNo);
            e.Property(x => x.FileNo).HasMaxLength(20);
            e.Property(x => x.Vessel).HasMaxLength(120);
            e.Property(x => x.Voyage).HasMaxLength(40);
            e.Property(x => x.Client).HasMaxLength(160);
            e.Property(x => x.Product).HasMaxLength(120);
            e.HasIndex(x => x.Vessel);
            e.HasIndex(x => x.Client);
            e.HasMany(x => x.BillsOfLading).WithOne(x => x.File).HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.ReleaseOrders).WithOne(x => x.File).HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<BillOfLading>(e =>
        {
            e.Property(x => x.BlNo).HasMaxLength(60);
            e.HasIndex(x => x.BlNo).IsUnique();
        });

        m.Entity<ReleaseOrder>(e =>
        {
            e.HasKey(x => x.ReleaseOrderNo);
            e.Property(x => x.ReleaseOrderNo).HasMaxLength(30);
        });

        m.Entity<WeighbridgeTicket>(e =>
        {
            e.HasKey(x => x.TicketNo);
            e.Property(x => x.TicketNo).HasMaxLength(30);
            e.Property(x => x.ApiRef).HasMaxLength(30);
            e.HasIndex(x => x.ApiRef).IsUnique();
            e.HasIndex(x => new { x.Direction, x.Status });
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ReleaseOrder>().WithMany().HasForeignKey(x => x.ReleaseOrderNo).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.NetMt);
        });

        m.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => new { x.FileNo, x.OccurredOn });
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<CargoDocument>(e =>
        {
            e.HasIndex(x => x.FileNo);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<Invoice>(e =>
        {
            e.HasKey(x => x.InvoiceNo);
            e.Property(x => x.InvoiceNo).HasMaxLength(20);
            e.HasIndex(x => x.FileNo);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.SignedAmount);
        });

        m.Entity<JournalEntry>(e =>
        {
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.JournalEntryId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Reference);
        });

        m.Entity<ReimbursableCost>(e =>
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict));

        m.Entity<VesselCost>(e => e.HasIndex(x => x.Vessel));

        m.Entity<Tariff>(e => e.Ignore(x => x.BagMt));

        m.Entity<AppUser>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(60);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.ClientName).HasMaxLength(160);
            e.HasIndex(x => x.Username).IsUnique();
        });
    }
}

public class UtcDateTimeOffsetConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
    v => v.ToUniversalTime(), v => v);

public static class Sequences
{
    public const string FileNo = "file_no_seq";
    public const string InvoiceNo = "invoice_no_seq";
    public const string TicketIn = "ticket_in_seq";
    public const string TicketOut = "ticket_out_seq";
    public const string ApiRef = "api_ref_seq";
    public const string ReleaseOrder = "release_order_seq";

    public static readonly (string Name, long Start)[] All =
    [
        (FileNo, 439), (InvoiceNo, 1002), (TicketIn, 18817), (TicketOut, 9459),
        (ApiRef, 0x7F3A22), (ReleaseOrder, 100)
    ];
}
