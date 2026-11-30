using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

/// <summary>
/// Loads the prototype's sample data into an empty database. Stock history is written as
/// daily ledger rows so balances and storage accruals derive from the same ledger as live work.
/// </summary>
public static class DbSeeder
{
    private static readonly TimeSpan Eat = TimeSpan.FromHours(3);

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Tariffs.AnyAsync(ct)) return;

        var tariff = new Tariff();
        db.Tariffs.Add(tariff);

        db.Files.AddRange(
            File("ORI-26-0425", "MV Ocean Pride", "V-112", new(2026, 10, 4), "Client A", "Urea (bulk)", 24850, true, true, new(2026, 10, 6),
                ("OPR/DAR/0425-01", 15000), ("OPR/DAR/0425-02", 10000)),
            File("ORI-26-0431", "MV Kilwa Star", "V-047", new(2026, 11, 10), "Client B", "DAP (bulk)", 7500, false, false, new(2026, 11, 12),
                ("KST/DAR/0431-01", 12000)),
            File("ORI-26-0438", "MV Rufiji", "V-009", new(2026, 11, 24), "Client C", "NPK (bulk)", 0, false, false, null,
                ("RFJ/DAR/0438-01", 5000), ("RFJ/DAR/0438-02", 3000)));

        db.ReleaseOrders.AddRange(
            new ReleaseOrder { ReleaseOrderNo = "RO-0425-014", FileNo = "ORI-26-0425", AuthorisedBags = 309400, IssuedOn = new(2026, 10, 18), Destination = "Transit to Zambia" },
            new ReleaseOrder { ReleaseOrderNo = "RO-0425-015", FileNo = "ORI-26-0425", AuthorisedBags = 6000, IssuedOn = new(2026, 11, 18), Destination = "Transit to Zambia" },
            new ReleaseOrder { ReleaseOrderNo = "RO-0425-016", FileNo = "ORI-26-0425", AuthorisedBags = 6000, IssuedOn = new(2026, 11, 19), Destination = "Local delivery" },
            new ReleaseOrder { ReleaseOrderNo = "RO-0431-003", FileNo = "ORI-26-0431", AuthorisedBags = 25000, IssuedOn = new(2026, 11, 15), Destination = "Local delivery" });

        db.Tickets.AddRange(
            In("WB-IN-18816", "API-7F3A21", "T 655 DLZ", "J. Mushi", 44.72m, 15.02m, 11, 48),
            In("WB-IN-18815", "API-7F3A1C", "T 214 DPQ", "A. Said", 43.95m, 14.81m, 11, 31),
            In("WB-IN-18814", "API-7F3A17", "T 870 DKC", "R. Kimaro", 45.02m, 15.36m, 11, 12),
            In("WB-IN-18813", "API-7F3A10", "T 331 DHX", "P. Massawe", 44.10m, 14.97m, 10, 57),
            In("WB-IN-18812", "API-7F3A0B", "T 482 DKL", "H. Ally", 44.36m, 14.92m, 10, 42, "Stores clerk"),
            In("WB-IN-18811", "API-7F3A02", "T 903 DMC", "S. Juma", 43.88m, 15.20m, 9, 58, "Stores clerk"),
            Out("WB-OUT-09458", "API-7F3A1F", "T 512 EBR", "M. Lyimo", "ORI-26-0425", "RO-0425-016", 600, 45.61m, 15.12m, 11, 40),
            Out("WB-OUT-09457", "API-7F3A19", "T 077 EAX", "D. Mrema", "ORI-26-0425", "RO-0425-016", 600, 45.01m, 14.98m, 11, 20),
            Out("WB-OUT-09456", "API-7F3A12", "T 640 EBC", "K. Nyoni", "ORI-26-0431", "RO-0431-003", 500, 40.08m, 15.05m, 11, 2),
            Out("WB-OUT-09455", "API-7F3A08", "T 119 EAB", "E. Swai", "ORI-26-0425", "RO-0425-015", 600, 45.10m, 15.08m, 10, 15, "Dispatch clerk"));

        // ---- stock ledger history (totals match the prototype once the confirmed tickets are added) ----
        var mv = new List<StockMovement>();
        // ORI-26-0425: 24,800 MT received, 24,600 MT bagged into 491,600 bags, 310,000 bags dispatched
        mv.AddRange(Spread(new(2026, 10, 6), 5, 24800m, (d, q) => Receipt("ORI-26-0425", d, q)));
        mv.AddRange(Bagging("ORI-26-0425", new(2026, 10, 8), 12, 24600m, 491600, tariff.BagMt));
        mv.Add(new StockMovement { FileNo = "ORI-26-0425", OccurredOn = new(2026, 11, 1), Kind = MovementKind.Rebagging, Reference = "Rebag shift", TornBags = 1250, RebaggedBags = 1250, RecordedBy = "Supervisor" });
        mv.AddRange(SpreadBags(new(2026, 10, 20), 30, 309400, (d, b) => Dispatch("ORI-26-0425", d, b, "RO-0425-014", tariff.BagMt)));
        mv.Add(Dispatch("ORI-26-0425", new(2026, 11, 19), 600, "RO-0425-015", tariff.BagMt, "WB-OUT-09455"));

        // ORI-26-0431: 7,350 MT received, 3,000 MT bagged into 59,940 bags, 20,000 bags dispatched
        mv.AddRange(Spread(new(2026, 11, 12), 7, 7350m - 29.44m - 28.68m, (d, q) => Receipt("ORI-26-0431", d, q)));
        mv.Add(Receipt("ORI-26-0431", new(2026, 11, 19), 28.68m, "WB-IN-18811"));
        mv.Add(Receipt("ORI-26-0431", new(2026, 11, 19), 29.44m, "WB-IN-18812"));
        mv.AddRange(Bagging("ORI-26-0431", new(2026, 11, 14), 5, 3000m, 59940, tariff.BagMt));
        mv.Add(new StockMovement { FileNo = "ORI-26-0431", OccurredOn = new(2026, 11, 18), Kind = MovementKind.Rebagging, Reference = "Rebag shift", TornBags = 180, RebaggedBags = 180, RecordedBy = "Supervisor" });
        mv.AddRange(SpreadBags(new(2026, 11, 16), 3, 20000, (d, b) => Dispatch("ORI-26-0431", d, b, "RO-0431-003", tariff.BagMt)));
        db.StockMovements.AddRange(mv);

        db.Invoices.Add(new Invoice { InvoiceNo = "INV-1001", FileNo = "ORI-26-0425", Kind = InvoiceKind.Advance, Description = "Handling advance 60%", BasisMt = 25000, Amount = 60000, IssuedOn = new(2026, 10, 8), Client = "Client A" });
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

        db.Documents.AddRange(
            Doc("ORI-26-0425", "OPR/DAR/0425-01", "Bill of lading", "BL_OPR_0425-01.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", "OPR/DAR/0425-02", "Bill of lading", "BL_OPR_0425-02.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", null, "Cargo manifest", "Manifest_OceanPride.pdf", new(2026, 10, 4)),
            Doc("ORI-26-0425", null, "Customs declaration", "Declaration_0425.pdf", new(2026, 10, 5)),
            Doc("ORI-26-0425", null, "Transit document (T1)", "T1_ZM_0425.pdf", new(2026, 10, 20)),
            Doc("ORI-26-0425", null, "Release order", "RO_0425_014.pdf", new(2026, 11, 18)),
            Doc("ORI-26-0431", "KST/DAR/0431-01", "Bill of lading", "BL_KST_0431-01.pdf", new(2026, 11, 10)),
            Doc("ORI-26-0431", null, "Cargo manifest", "Manifest_KilwaStar.pdf", new(2026, 11, 10)),
            Doc("ORI-26-0438", null, "Cargo manifest", "Manifest_Rufiji.pdf", new(2026, 11, 17)));

        db.VesselCosts.AddRange(
            Cost("MV Ocean Pride", "Equipment hire & fuel", "Front loaders and conveyors, discharge and bagging", 9800, new(2026, 11, 5)),
            Cost("MV Ocean Pride", "Consumables", "Stitching thread, pallets, tarpaulins", 2950, new(2026, 10, 28)),
            Cost("MV Ocean Pride", "Tally & weighbridge clerks", "Casual tally clerks, 3 shifts", 3100, new(2026, 10, 31)),
            Cost("MV Ocean Pride", "Security & yard", "Stack security and yard cleaning", 2400, new(2026, 10, 31)),
            Cost("MV Kilwa Star", "Equipment hire & fuel", "Front loaders, discharge", 3200, new(2026, 11, 16)),
            Cost("MV Kilwa Star", "Consumables", "Stitching thread and tarpaulins", 360, new(2026, 11, 17)),
            Cost("MV Kilwa Star", "Tally & weighbridge clerks", "Casual tally clerks", 900, new(2026, 11, 18)),
            Cost("MV Kilwa Star", "Security & yard", "Stack security", 700, new(2026, 11, 18)),
            Cost("MV Rufiji", "Other direct costs", "Pre-arrival planning and stack preparation", 400, new(2026, 11, 18)));

        await db.SaveChangesAsync(ct);
    }

    private static CargoFile File(string no, string vessel, string voyage, DateOnly eta, string client, string product,
        decimal discharged, bool dischargeDone, bool baggingClosed, DateOnly? firstIn, params (string No, decimal Qty)[] bls)
    {
        var f = new CargoFile
        {
            FileNo = no, Vessel = vessel, Voyage = voyage, Eta = eta, Client = client, Product = product,
            DischargedMt = discharged, DischargeDone = dischargeDone, BaggingClosed = baggingClosed,
            BaggingClosedOn = baggingClosed ? new DateOnly(2026, 10, 19) : null, FirstReceiptOn = firstIn,
            BillsOfLading = bls.Select(b => new BillOfLading { BlNo = b.No, Consignee = client, QuantityMt = b.Qty }).ToList()
        };
        f.RecalculateManifest();
        return f;
    }

    private static DateTimeOffset At(int h, int m) => new(2026, 11, 19, h, m, 0, Eat);

    private static WeighbridgeTicket In(string no, string api, string truck, string driver, decimal gross, decimal tare, int h, int m, string? by = null) => new()
    {
        TicketNo = no, ApiRef = api, Direction = TicketDirection.In, Truck = truck, Driver = driver, FileNo = "ORI-26-0431",
        GrossT = gross, TareT = tare, WeighedAt = At(h, m),
        Status = by is null ? TicketStatus.Pending : TicketStatus.Confirmed, ConfirmedBy = by, ConfirmedAt = by is null ? null : At(h, m).AddMinutes(5)
    };

    private static WeighbridgeTicket Out(string no, string api, string truck, string driver, string file, string ro, int bags, decimal gross, decimal tare, int h, int m, string? by = null) => new()
    {
        TicketNo = no, ApiRef = api, Direction = TicketDirection.Out, Truck = truck, Driver = driver, FileNo = file,
        ReleaseOrderNo = ro, Bags = bags, GrossT = gross, TareT = tare, WeighedAt = At(h, m),
        Status = by is null ? TicketStatus.Pending : TicketStatus.Confirmed, ConfirmedBy = by, ConfirmedAt = by is null ? null : At(h, m).AddMinutes(5)
    };

    private static StockMovement Receipt(string file, DateOnly d, decimal mt, string reference = "Opening balance") => new()
    { FileNo = file, OccurredOn = d, Kind = MovementKind.Receipt, Reference = reference, ReceivedMt = mt, RecordedBy = "Stores clerk" };

    private static StockMovement Dispatch(string file, DateOnly d, int bags, string ro, decimal bagMt, string reference = "Opening balance") => new()
    { FileNo = file, OccurredOn = d, Kind = MovementKind.Dispatch, Reference = reference, ReleaseOrderNo = ro, BagsOut = bags, RecordedBy = "Dispatch clerk" };

    private static IEnumerable<StockMovement> Bagging(string file, DateOnly start, int days, decimal bulkMt, int bags, decimal bagMt)
    {
        var bulkParts = SplitDecimal(bulkMt, days);
        var bagParts = SplitInt(bags, days);
        for (var i = 0; i < days; i++)
            yield return new StockMovement
            {
                FileNo = file, OccurredOn = start.AddDays(i), Kind = MovementKind.Bagging, Reference = "Bagging shift",
                BulkToBagMt = bulkParts[i], BagsMade = bagParts[i], LossMt = bulkParts[i] - bagParts[i] * bagMt, RecordedBy = "Bagging supervisor"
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

    private static CargoDocument Doc(string file, string? bl, string type, string name, DateOnly d) => new()
    { FileNo = file, BlNo = bl, Type = type, FileName = name, UploadedAt = new DateTimeOffset(d.ToDateTime(new TimeOnly(9, 0)), Eat) };

    private static VesselCost Cost(string vessel, string cat, string desc, decimal amount, DateOnly d) => new()
    { Vessel = vessel, Category = cat, Description = desc, Amount = amount, PostedOn = d };
}
