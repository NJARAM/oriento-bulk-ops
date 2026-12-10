using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // ---- master data ----
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Vessel> Vessels => Set<Vessel>();
    public DbSet<CostCategory> CostCategories => Set<CostCategory>();
    public DbSet<BagSize> BagSizes => Set<BagSize>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<PortCharge> PortCharges => Set<PortCharge>();

    // ---- operations ----
    public DbSet<CargoFile> Files => Set<CargoFile>();
    public DbSet<BillOfLading> BillsOfLading => Set<BillOfLading>();
    public DbSet<FileTariff> FileTariffs => Set<FileTariff>();
    public DbSet<WeighbridgeTicket> Tickets => Set<WeighbridgeTicket>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<CargoDocument> Documents => Set<CargoDocument>();
    public DbSet<BaggingEntry> BaggingEntries => Set<BaggingEntry>();

    // ---- finance ----
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<JournalEntry> Journals => Set<JournalEntry>();
    public DbSet<ReimbursableCost> Reimbursables => Set<ReimbursableCost>();
    public DbSet<VesselCost> VesselCosts => Set<VesselCost>();
    public DbSet<Tariff> Tariffs => Set<Tariff>();
    public DbSet<InvoiceRequest> InvoiceRequests => Set<InvoiceRequest>();

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<SystemSettings> Settings => Set<SystemSettings>();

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
        b.Properties<BaggingShift>().HaveConversion<string>().HaveMaxLength(8);
        b.Properties<ApprovalStatus>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<InvoiceRequestKind>().HaveConversion<string>().HaveMaxLength(16);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        foreach (var (name, start) in Sequences.All)
            m.HasSequence<long>(name).StartsAt(start);

        // ---- master data: unique names ----
        m.Entity<Client>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.ContactPerson).HasMaxLength(120);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(160);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.TaxNumber).HasMaxLength(40);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasIndex(x => x.Code).IsUnique();
        });
        m.Entity<Product>(e => { e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.Description).HasMaxLength(300); e.HasIndex(x => x.Name).IsUnique(); });
        m.Entity<Vessel>(e => { e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.ImoNumber).HasMaxLength(20); e.HasIndex(x => x.Name).IsUnique(); });
        m.Entity<CostCategory>(e => { e.Property(x => x.Name).HasMaxLength(80); e.HasIndex(x => x.Name).IsUnique(); });
        m.Entity<BagSize>(e => { e.Property(x => x.Name).HasMaxLength(40); e.HasIndex(x => x.Name).IsUnique(); e.HasIndex(x => x.Kg).IsUnique(); e.Ignore(x => x.Mt); });
        m.Entity<DocumentType>(e => { e.Property(x => x.Name).HasMaxLength(80); e.HasIndex(x => x.Name).IsUnique(); });
        m.Entity<PortCharge>(e => { e.Property(x => x.Name).HasMaxLength(80); e.HasIndex(x => x.Name).IsUnique(); });

        // ---- files ----
        m.Entity<CargoFile>(e =>
        {
            e.HasKey(x => x.FileNo);
            e.Property(x => x.FileNo).HasMaxLength(20);
            e.Property(x => x.Voyage).HasMaxLength(40);
            e.Property(x => x.Destination).HasMaxLength(120);
            e.HasOne(x => x.Vessel).WithMany().HasForeignKey(x => x.VesselId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.BillsOfLading).WithOne(x => x.File).HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tariff).WithOne().HasForeignKey<FileTariff>(x => x.FileNo).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<BillOfLading>(e =>
        {
            e.Property(x => x.BlNo).HasMaxLength(60);
            e.HasIndex(x => x.BlNo).IsUnique();
        });

        m.Entity<FileTariff>(e =>
        {
            e.HasKey(x => x.FileNo);
            e.Property(x => x.FileNo).HasMaxLength(20);
            e.HasOne(x => x.DefaultBagSize).WithMany().HasForeignKey(x => x.DefaultBagSizeId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.CreatedBy).HasMaxLength(120);
        });

        m.Entity<WeighbridgeTicket>(e =>
        {
            e.HasKey(x => x.TicketNo);
            e.Property(x => x.TicketNo).HasMaxLength(30);
            e.Property(x => x.ApiRef).HasMaxLength(30);
            e.HasIndex(x => x.ApiRef).IsUnique();
            e.HasIndex(x => new { x.Direction, x.Status });
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.BagSize).WithMany().HasForeignKey(x => x.BagSizeId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.NetMt);
        });

        m.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => new { x.FileNo, x.OccurredOn });
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.BagSize).WithMany().HasForeignKey(x => x.BagSizeId).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<BaggingEntry>(e =>
        {
            e.HasIndex(x => new { x.FileNo, x.Status });
            e.Property(x => x.RequestedBy).HasMaxLength(120);
            e.Property(x => x.DecidedBy).HasMaxLength(120);
            e.Property(x => x.RejectReason).HasMaxLength(300);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.BagSize).WithMany().HasForeignKey(x => x.BagSizeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StockMovement>().WithMany().HasForeignKey(x => x.MovementId).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<CargoDocument>(e =>
        {
            e.HasIndex(x => x.FileNo);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DocumentType).WithMany().HasForeignKey(x => x.DocumentTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        // ---- finance ----
        m.Entity<Invoice>(e =>
        {
            e.HasKey(x => x.InvoiceNo);
            e.Property(x => x.InvoiceNo).HasMaxLength(20);
            e.HasIndex(x => x.FileNo);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.SignedAmount);
        });

        m.Entity<JournalEntry>(e =>
        {
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.JournalEntryId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Reference);
        });

        m.Entity<ReimbursableCost>(e =>
        {
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PortCharge).WithMany().HasForeignKey(x => x.PortChargeId).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<InvoiceRequest>(e =>
        {
            e.Property(x => x.RequestedBy).HasMaxLength(120);
            e.Property(x => x.DecidedBy).HasMaxLength(120);
            e.Property(x => x.RejectReason).HasMaxLength(300);
            e.Property(x => x.InvoiceNo).HasMaxLength(20);
            e.HasOne<CargoFile>().WithMany().HasForeignKey(x => x.FileNo).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ReimbursableCost>().WithMany().HasForeignKey(x => x.ReimbursableId).OnDelete(DeleteBehavior.Restrict);
            // At most one open request per file and kind (per cost line for recharges).
            e.HasIndex(x => new { x.FileNo, x.Kind, x.ReimbursableId }).IsUnique().HasFilter("\"Status\" = 'Pending'").AreNullsDistinct(false);
        });

        m.Entity<VesselCost>(e =>
        {
            e.HasOne(x => x.Vessel).WithMany().HasForeignKey(x => x.VesselId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CostCategory).WithMany().HasForeignKey(x => x.CostCategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<Tariff>(e =>
            e.HasOne<BagSize>().WithMany().HasForeignKey(x => x.DefaultBagSizeId).OnDelete(DeleteBehavior.Restrict));

        m.Entity<AppUser>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(60);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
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

    public static readonly (string Name, long Start)[] All =
    [
        (FileNo, 439), (InvoiceNo, 1002), (TicketIn, 18817), (TicketOut, 9459), (ApiRef, 0x7F3A22)
    ];
}
