using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

/// <summary>
/// Loads sample data (three files: two Sulphur, one Ammonium Nitrate) into a database with no files.
/// Stock history is written as daily ledger rows so balances and storage derive from the same ledger
/// as live work. Requires <see cref="MasterDataSeeder"/> to have run first.
/// </summary>
public static class DbSeeder
{
    private static readonly TimeSpan Eat = TimeSpan.FromHours(3);

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Files.AnyAsync(ct)) return;

        var defaults = await db.Tariffs.SingleAsync(ct);
        var sulphur = await db.Products.SingleAsync(p => p.Name == "Sulphur", ct);
        var an = await db.Products.SingleAsync(p => p.Name == "Ammonium Nitrate", ct);
        var bag50 = await db.BagSizes.SingleAsync(b => b.Kg == 50, ct);
        var cats = await db.CostCategories.ToDictionaryAsync(c => c.Name, ct);
        var docTypes = await db.DocumentTypes.ToDictionaryAsync(d => d.Name, ct);

        var clientA = await ClientAsync(db, "Client A", "CLA", ct);
        var clientB = await ClientAsync(db, "Client B", "CLB", ct);
        var clientC = await ClientAsync(db, "Client C", "CLC", ct);
        var oceanPride = new Vessel { Name = "MV Ocean Pride", ImoNumber = "9412365" };
        var kilwaStar = new Vessel { Name = "MV Kilwa Star", ImoNumber = "9387201" };
        var rufiji = new Vessel { Name = "MV Rufiji", ImoNumber = "9556120" };
        db.Vessels.AddRange(oceanPride, kilwaStar, rufiji);
        await db.SaveChangesAsync(ct);

        CargoFile File(string no, Vessel v, string voyage, DateOnly eta, Client c, Product p, decimal discharged, bool dischargeDone,
            bool baggingClosed, DateOnly? firstIn, params (string No, decimal Qty)[] bls)
        {
            var f = new CargoFile
            {
                FileNo = no, VesselId = v.Id, Voyage = voyage, Eta = eta, ClientId = c.Id, ProductId = p.Id,
                DischargedMt = discharged, DischargeDone = dischargeDone, BaggingClosed = baggingClosed,
                BaggingClosedOn = baggingClosed ? new DateOnly(2026, 10, 19) : null, FirstReceiptOn = firstIn,
                BillsOfLading = bls.Select(b => new BillOfLading { BlNo = b.No, QuantityMt = b.Qty }).ToList(),
                Tariff = FileTariff.FromDefaults(no, defaults)
            };
            f.RecalculateManifest();
            return f;
        }

        db.Files.AddRange(
            File("ORI-26-0425", oceanPride, "V-112", new(2026, 10, 4), clientA, sulphur, 24850, true, true, new(2026, 10, 6),
                ("OPR/DAR/0425-01", 15000), ("OPR/DAR/0425-02", 10000)),
            File("ORI-26-0431", kilwaStar, "V-047", new(2026, 11, 10), clientB, an, 7500, false, false, new(2026, 11, 12),
                ("KST/DAR/0431-01", 12000)),
            File("ORI-26-0438", rufiji, "V-009", new(2026, 11, 24), clientC, sulphur, 0, false, false, null,
                ("RFJ/DAR/0438-01", 5000), ("RFJ/DAR/0438-02", 3000)));

        db.Tickets.AddRange(
            In("WB-IN-18816", "API-7F3A21", "T 655 DLZ", "J. Mushi", 44.72m, 15.02m, 11, 48),
            In("WB-IN-18815", "API-7F3A1C", "T 214 DPQ", "A. Said", 43.95m, 14.81m, 11, 31),
            In("WB-IN-18814", "API-7F3A17", "T 870 DKC", "R. Kimaro", 45.02m, 15.36m, 11, 12),
            In("WB-IN-18813", "API-7F3A10", "T 331 DHX", "P. Massawe", 44.10m, 14.97m, 10, 57),
            In("WB-IN-18812", "API-7F3A0B", "T 482 DKL", "H. Ally", 44.36m, 14.92m, 10, 42, "Stores clerk"),
            In("WB-IN-18811", "API-7F3A02", "T 903 DMC", "S. Juma", 43.88m, 15.20m, 9, 58, "Stores clerk"),
            Out("WB-OUT-09458", "API-7F3A1F", "T 512 EBR", "M. Lyimo", "ORI-26-0425", bag50, 600, 45.61m, 15.12m, 11, 40),
            Out("WB-OUT-09457", "API-7F3A19", "T 077 EAX", "D. Mrema", "ORI-26-0425", bag50, 600, 45.01m, 14.98m, 11, 20),
            Out("WB-OUT-09456", "API-7F3A12", "T 640 EBC", "K. Nyoni", "ORI-26-0431", bag50, 500, 40.08m, 15.05m, 11, 2),
            Out("WB-OUT-09455", "API-7F3A08", "T 119 EAB", "E. Swai", "ORI-26-0425", bag50, 600, 45.10m, 15.08m, 10, 15, "Dispatch clerk"));

        // ---- stock ledger history (50 kg bags) ----
        var mv = new List<StockMovement>();
        mv.AddRange(Spread(new(2026, 10, 6), 5, 24800m, (d, q) => Receipt("ORI-26-0425", d, q)));
        mv.AddRange(Bagging("ORI-26-0425", new(2026, 10, 8), 12, 24600m, 491600, bag50));
        mv.Add(Rebag("ORI-26-0425", new(2026, 11, 1), 1250, 1250, bag50));
        mv.AddRange(SpreadBags(new(2026, 10, 20), 30, 309400, (d, b) => Dispatch("ORI-26-0425", d, b, bag50)));
        mv.Add(Dispatch("ORI-26-0425", new(2026, 11, 19), 600, bag50, "WB-OUT-09455"));

        mv.AddRange(Spread(new(2026, 11, 12), 7, 7350m - 29.44m - 28.68m, (d, q) => Receipt("ORI-26-0431", d, q)));
        mv.Add(Receipt("ORI-26-0431", new(2026, 11, 19), 28.68m, "WB-IN-18811"));
        mv.Add(Receipt("ORI-26-0431", new(2026, 11, 19), 29.44m, "WB-IN-18812"));
        mv.AddRange(Bagging("ORI-26-0431", new(2026, 11, 14), 5, 3000m, 59940, bag50));
        mv.Add(Rebag("ORI-26-0431", new(2026, 11, 18), 180, 180, bag50));
        mv.AddRange(SpreadBags(new(2026, 11, 16), 3, 20000, (d, b) => Dispatch("ORI-26-0431", d, b, bag50)));
        db.StockMovements.AddRange(mv);

        db.Invoices.Add(new Invoice { InvoiceNo = "INV-1001", FileNo = "ORI-26-0425", Kind = InvoiceKind.Advance, Description = "Handling advance 60% on manifested quantity", BasisMt = 25000, Amount = 60000, IssuedOn = new(2026, 10, 8), ClientId = clientA.Id });
        db.Journals.Add(new JournalEntry
        {
            PostedOn = new(2026, 10, 8), Reference = "INV-1001", Narration = "Handling advance 60% · ORI-26-0425",
            Lines = [new() { Side = JournalSide.Dr, Account = "Trade debtors - Client A", Amount = 60000 },
                     new() { Side = JournalSide.Cr, Account = "Handling revenue (advance billing)", Amount = 60000 }]
        });

        db.Reimbursables.AddRange(
            new ReimbursableCost { FileNo = "ORI-26-0425", Description = "Port charges paid on client behalf", Amount = 3450, PaidOn = new(2026, 10, 7) },
            new ReimbursableCost { FileNo = "ORI-26-0425", Description = "Agency and documentation fees", Amount = 1200, PaidOn = new(2026, 10, 7) },
            new ReimbursableCost { FileNo = "ORI-26-0431", Description = "Fumigation of bulk stack", Amount = 860, PaidOn = new(2026, 11, 14) });

        CargoDocument Doc(string file, string? bl, string type, string name, DateOnly d) => new()
        { FileNo = file, BlNo = bl, DocumentTypeId = docTypes[type].Id, FileName = name, UploadedAt = new DateTimeOffset(d.ToDateTime(new TimeOnly(9, 0)), Eat) };
        db.Documents.AddRange(
            Doc("ORI-26-0425", "OPR/DAR/0425-01", "Bill of lading", "BL_OPR_0425-01.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", "OPR/DAR/0425-02", "Bill of lading", "BL_OPR_0425-02.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", null, "Cargo manifest", "Manifest_OceanPride.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", null, "Customs declaration", "Declaration_0425.pdf", new(2026, 10, 5)),
            Doc("ORI-26-0425", null, "Transit document (T1)", "T1_ZM_0425.pdf", new(2026, 10, 20)),
            Doc("ORI-26-0431", "KST/DAR/0431-01", "Bill of lading", "BL_KST_0431-01.pdf", new(2026, 11, 10)),
            Doc("ORI-26-0431", null, "Cargo manifest", "Manifest_KilwaStar.pdf", new(2026, 11, 10)),
            Doc("ORI-26-0438", null, "Cargo manifest", "Manifest_Rufiji.pdf", new(2026, 11, 17)));

        VesselCost Cost(Vessel v, string cat, string desc, decimal amount, DateOnly d) => new()
        { VesselId = v.Id, CostCategoryId = cats[cat].Id, Description = desc, Amount = amount, PostedOn = d };
        db.VesselCosts.AddRange(
            Cost(oceanPride, "Equipment hire & fuel", "Front loaders and conveyors, discharge and bagging", 9800, new(2026, 11, 5)),
            Cost(oceanPride, "Consumables", "Stitching thread, pallets, tarpaulins", 2950, new(2026, 10, 28)),
            Cost(oceanPride, "Tally & weighbridge clerks", "Casual tally clerks, 3 shifts", 3100, new(2026, 10, 31)),
            Cost(oceanPride, "Security & yard", "Stack security and yard cleaning", 2400, new(2026, 10, 31)),
            Cost(kilwaStar, "Equipment hire & fuel", "Front loaders, discharge", 3200, new(2026, 11, 16)),
            Cost(kilwaStar, "Consumables", "Stitching thread and tarpaulins", 360, new(2026, 11, 17)),
            Cost(kilwaStar, "Tally & weighbridge clerks", "Casual tally clerks", 900, new(2026, 11, 18)),
            Cost(kilwaStar, "Security & yard", "Stack security", 700, new(2026, 11, 18)),
            Cost(rufiji, "Other direct costs", "Pre-arrival planning and stack preparation", 400, new(2026, 11, 18)));

        await db.SaveChangesAsync(ct);
    }

    private static async Task<Client> ClientAsync(AppDbContext db, string name, string code, CancellationToken ct)
    {
        var c = await db.Clients.SingleOrDefaultAsync(x => x.Name == name, ct);
        if (c is not null) return c;
        c = new Client { Name = name, Code = code };
        db.Clients.Add(c);
        return c;
    }

    private static DateTimeOffset At(int h, int m) => new(2026, 11, 19, h, m, 0, Eat);

    private static WeighbridgeTicket In(string no, string api, string truck, string driver, decimal gross, decimal tare, int h, int m, string? by = null) => new()
    {
        TicketNo = no, ApiRef = api, Direction = TicketDirection.In, Truck = truck, Driver = driver, FileNo = "ORI-26-0431",
        GrossT = gross, TareT = tare, WeighedAt = At(h, m),
        Status = by is null ? TicketStatus.Pending : TicketStatus.Confirmed, ConfirmedBy = by, ConfirmedAt = by is null ? null : At(h, m).AddMinutes(5)
    };

    private static WeighbridgeTicket Out(string no, string api, string truck, string driver, string file, BagSize size, int bags, decimal gross, decimal tare, int h, int m, string? by = null) => new()
    {
        TicketNo = no, ApiRef = api, Direction = TicketDirection.Out, Truck = truck, Driver = driver, FileNo = file,
        BagSizeId = size.Id, Bags = bags, GrossT = gross, TareT = tare, WeighedAt = At(h, m),
        Status = by is null ? TicketStatus.Pending : TicketStatus.Confirmed, ConfirmedBy = by, ConfirmedAt = by is null ? null : At(h, m).AddMinutes(5)
    };

    private static StockMovement Receipt(string file, DateOnly d, decimal mt, string reference = "Opening balance") => new()
    { FileNo = file, OccurredOn = d, Kind = MovementKind.Receipt, Reference = reference, ReceivedMt = mt, RecordedBy = "Stores clerk" };

    private static StockMovement Dispatch(string file, DateOnly d, int bags, BagSize size, string reference = "Opening balance") => new()
    { FileNo = file, OccurredOn = d, Kind = MovementKind.Dispatch, Reference = reference, BagSizeId = size.Id, BagsOut = bags, RecordedBy = "Dispatch clerk" };

    private static StockMovement Rebag(string file, DateOnly d, int torn, int rebagged, BagSize size) => new()
    { FileNo = file, OccurredOn = d, Kind = MovementKind.Rebagging, Reference = "Rebag shift", BagSizeId = size.Id, TornBags = torn, RebaggedBags = rebagged, RecordedBy = "Supervisor" };

    private static IEnumerable<StockMovement> Bagging(string file, DateOnly start, int days, decimal bulkMt, int bags, BagSize size)
    {
        var bulkParts = SplitDecimal(bulkMt, days);
        var bagParts = SplitInt(bags, days);
        for (var i = 0; i < days; i++)
            yield return new StockMovement
            {
                FileNo = file, OccurredOn = start.AddDays(i), Kind = MovementKind.Bagging, Reference = $"Bagging shift · {size.Name}",
                BagSizeId = size.Id, BulkToBagMt = bulkParts[i], BagsMade = bagParts[i], LossMt = bulkParts[i] - bagParts[i] * size.Mt, RecordedBy = "Bagging supervisor"
            };
    }

    private static IEnumerable<StockMovement> Spread(DateOnly start, int days, decimal total, Func<DateOnly, decimal, StockMovement> make)
    {
        var parts = SplitDecimal(total, days);
        for (var i = 0; i < days; i++) yield return make(start.AddDays(i), parts[i]);
    }

    private static IEnumerable<StockMovement> SpreadBags(DateOnly start, int days, int total, Func<DateOnly, int, StockMovement> make)
    {
        var parts = SplitInt(total, days);
        for (var i = 0; i < days; i++) yield return make(start.AddDays(i), parts[i]);
    }

    private static decimal[] SplitDecimal(decimal total, int n)
    {
        var each = Math.Round(total / n, 2);
        var parts = Enumerable.Repeat(each, n).ToArray();
        parts[^1] = total - each * (n - 1);
        return parts;
    }

    private static int[] SplitInt(int total, int n)
    {
        var each = total / n;
        var parts = Enumerable.Repeat(each, n).ToArray();
        parts[^1] = total - each * (n - 1);
        return parts;
    }
}
