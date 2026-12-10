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
    /// <summary>Client billed; fixed once the file has invoices.</summary>
    public int ClientId { get; set; }
    public Client? Client { get; set; }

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
    /// <summary>Port charge type from master data. Null on lines recorded before charge types existed.</summary>
    public int? PortChargeId { get; set; }
    public PortCharge? PortCharge { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    public string? InvoiceNo { get; set; }
}

/// <summary>
/// An invoice someone has asked to raise. Nothing is invoiced or journalised until a different user approves it;
/// the amount is recalculated at approval from that day's figures.
/// </summary>
public class InvoiceRequest
{
    public int Id { get; set; }
    public string FileNo { get; set; } = "";
    public InvoiceRequestKind Kind { get; set; }
    /// <summary>For <see cref="InvoiceRequestKind.Recharge"/>: the reimbursable cost to recharge.</summary>
    public int? ReimbursableId { get; set; }
    public string Description { get; set; } = "";
    /// <summary>Amount when requested, shown to the approver. The invoice uses the amount at approval.</summary>
    public decimal Amount { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;
    public int RequestedById { get; set; }
    public string RequestedBy { get; set; } = "";
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public int? DecidedById { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? RejectReason { get; set; }
    public string? InvoiceNo { get; set; }
}

/// <summary>Direct cost posted against a vessel call (cost centre).</summary>
public class VesselCost
{
    public int Id { get; set; }
    public int VesselId { get; set; }
    public Vessel? Vessel { get; set; }
    public int CostCategoryId { get; set; }
    public CostCategory? CostCategory { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly PostedOn { get; set; }
}

/// <summary>
/// Single row: the default rates copied into each new file's <see cref="FileTariff"/>, and the company's
/// own direct-cost rates used by the vessel P&amp;L. Changing a default does not change existing files.
/// </summary>
public class Tariff
{
    public int Id { get; set; } = 1;
    public decimal HandlingRate { get; set; } = 4.00m;
    public int AdvancePct { get; set; } = 60;
    public AdvanceBasis AdvanceBasis { get; set; } = AdvanceBasis.Manifest;
    public bool TrueUp { get; set; } = true;
    public decimal StorageRate { get; set; } = 0.10m;
    public int FreeDays { get; set; } = 21;
    public int DefaultBagSizeId { get; set; }
    public decimal TolerancePct { get; set; } = 0.5m;
    public decimal DischargeLabourPerMt { get; set; } = 0.75m;
    public decimal BaggingLabourPerBag { get; set; } = 0.03m;
    public decimal RebaggingLabourPerBag { get; set; } = 0.30m;
}

/// <summary>Values loaded into an empty database; afterwards the lists are maintained as master data.</summary>
public static class MasterDefaults
{
    public static readonly string[] Products = ["Sulphur", "Ammonium Nitrate"];

    public static readonly (string Name, int Kg)[] BagSizes = [("25 kg", 25), ("50 kg", 50), ("1 tonne", 1000)];

    public static readonly string[] CostCategories =
    [
        "Equipment hire & fuel", "Consumables", "Tally & weighbridge clerks",
        "Security & yard", "Stevedoring (subcontract)", "Other direct costs"
    ];

    public static readonly string[] PortCharges =
    [
        "Port handling", "GSLA charges", "Wharfage", "Amendment charges", "Vessel trimming cost",
        "Transport cost", "Agency fees", "Other reimbursement"
    ];

    public static readonly string[] DocumentTypes =
    [
        "Bill of lading", "Cargo manifest", "Customs declaration", "Transit document (T1)",
        "Release order", "Delivery note", "Invoice"
    ];
}

/// <summary>Single row of switches that administrators change from the screens.</summary>
public class SystemSettings
{
    public int Id { get; set; } = 1;
    /// <summary>Lets permitted users create dummy weighbridge tickets for demos and training.</summary>
    public bool DemoTicketsEnabled { get; set; } = true;
}
