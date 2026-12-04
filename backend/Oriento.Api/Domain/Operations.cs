namespace Oriento.Api.Domain;

public class WeighbridgeTicket
{
    public string TicketNo { get; set; } = "";
    public string ApiRef { get; set; } = "";
    public TicketDirection Direction { get; set; }
    public string Truck { get; set; } = "";
    public string Driver { get; set; } = "";
    public string FileNo { get; set; } = "";
    /// <summary>Outbound only: bags on the truck and their size.</summary>
    public int? Bags { get; set; }
    public int? BagSizeId { get; set; }
    public BagSize? BagSize { get; set; }
    public decimal GrossT { get; set; }
    public decimal TareT { get; set; }
    public DateTimeOffset WeighedAt { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.Pending;
    public string? ConfirmedBy { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string? RejectReason { get; set; }
    public bool VarianceApproved { get; set; }
    public string? VarianceApprovedBy { get; set; }
    /// <summary>Dummy ticket created on the Weighbridge page for demos and training, not by the weighbridge.</summary>
    public bool IsDemo { get; set; }

    public decimal NetMt => GrossT - TareT;
}

/// <summary>
/// The stock ledger. Every change to a file's stock is one row of deltas; balances and
/// daily storage are derived from this table only. Rows that move bags name the bag size.
/// </summary>
public class StockMovement
{
    public long Id { get; set; }
    public string FileNo { get; set; } = "";
    public DateOnly OccurredOn { get; set; }
    public MovementKind Kind { get; set; }
    public string Reference { get; set; } = "";
    public int? BagSizeId { get; set; }
    public BagSize? BagSize { get; set; }
    /// <summary>Bagging shift (day or night) the movement was posted for.</summary>
    public BaggingShift? Shift { get; set; }

    public decimal ReceivedMt { get; set; }
    public decimal BulkToBagMt { get; set; }
    public int BagsMade { get; set; }
    public decimal LossMt { get; set; }
    public int TornBags { get; set; }
    public int RebaggedBags { get; set; }
    public decimal BulkOutMt { get; set; }
    public int BagsOut { get; set; }

    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
    public string RecordedBy { get; set; } = "";
}

public class CargoDocument
{
    public int Id { get; set; }
    public string FileNo { get; set; } = "";
    public string? BlNo { get; set; }
    public int DocumentTypeId { get; set; }
    public DocumentType? DocumentType { get; set; }
    public string FileName { get; set; } = "";
    public string? StoredName { get; set; }
    public string? ContentType { get; set; }
    public long SizeBytes { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
}
