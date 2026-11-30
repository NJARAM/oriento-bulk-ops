namespace Oriento.Api.Domain;

public class Invoice
{
    public string InvoiceNo { get; set; } = "";
    public string FileNo { get; set; } = "";
    public InvoiceKind Kind { get; set; }
    public string Description { get; set; } = "";
    public decimal BasisMt { get; set; }
    /// <summary>Always positive. A credit note reduces what the client owes.</summary>
    public decimal Amount { get; set; }
    public DateOnly IssuedOn { get; set; }
    public string Client { get; set; } = "";

    public decimal SignedAmount => Kind == InvoiceKind.CreditNote ? -Amount : Amount;
}

public class JournalEntry
{
    public int Id { get; set; }
    public DateOnly PostedOn { get; set; }
    public string Reference { get; set; } = "";
    public string Narration { get; set; } = "";
    public List<JournalLine> Lines { get; set; } = [];
}

public class JournalLine
{
    public int Id { get; set; }
    public int JournalEntryId { get; set; }
    public JournalSide Side { get; set; }
    public string Account { get; set; } = "";
    public decimal Amount { get; set; }
}

/// <summary>Cost paid on the client's behalf, recovered by recharge. Pass-through: not in the vessel P&amp;L.</summary>
public class ReimbursableCost
{
    public int Id { get; set; }
    public string FileNo { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    public string? InvoiceNo { get; set; }
}

/// <summary>Direct cost posted against a vessel call (cost centre).</summary>
public class VesselCost
{
    public int Id { get; set; }
    public string Vessel { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly PostedOn { get; set; }
}

/// <summary>Single-row table of tariffs, billing rules and cost rates.</summary>
public class Tariff
{
    public int Id { get; set; } = 1;
    public decimal HandlingRate { get; set; } = 4.00m;
    public int AdvancePct { get; set; } = 60;
    public AdvanceBasis AdvanceBasis { get; set; } = AdvanceBasis.Manifest;
    public bool TrueUp { get; set; } = true;
    public decimal StorageRate { get; set; } = 0.10m;
    public int FreeDays { get; set; } = 21;
    public int BagKg { get; set; } = 50;
    public decimal TolerancePct { get; set; } = 0.5m;
    public decimal DischargeLabourPerMt { get; set; } = 0.75m;
    public decimal BaggingLabourPerBag { get; set; } = 0.03m;
    public decimal RebaggingLabourPerBag { get; set; } = 0.30m;

    public decimal BagMt => BagKg / 1000m;
}

public static class CostCategories
{
    public static readonly string[] All =
    [
        "Equipment hire & fuel", "Consumables", "Tally & weighbridge clerks",
        "Security & yard", "Stevedoring (subcontract)", "Other direct costs"
    ];
}

public static class DocumentTypes
{
    public static readonly string[] All =
    [
        "Bill of lading", "Cargo manifest", "Customs declaration", "Transit document (T1)",
        "Release order", "Delivery note", "Invoice"
    ];
}
