namespace Oriento.Api.Domain;

/// <summary>
/// A cargo file opened by the documentation officer for one consignment on one vessel call.
/// Its file number is the key used by receiving, bagging, billing and dispatch.
/// </summary>
public class CargoFile
{
    public string FileNo { get; set; } = "";
    public string Vessel { get; set; } = "";
    public string Voyage { get; set; } = "";
    public DateOnly Eta { get; set; }
    public string Client { get; set; } = "";
    public string Product { get; set; } = "";

    /// <summary>Sum of the BL quantities; kept in step by <see cref="RecalculateManifest"/>.</summary>
    public decimal ManifestMt { get; set; }

    /// <summary>Ship-side discharged figure. Never lower than received.</summary>
    public decimal DischargedMt { get; set; }

    public bool DischargeDone { get; set; }
    public bool BaggingClosed { get; set; }
    public DateOnly? BaggingClosedOn { get; set; }
    public DateOnly? FirstReceiptOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<BillOfLading> BillsOfLading { get; set; } = [];
    public List<ReleaseOrder> ReleaseOrders { get; set; } = [];

    public void RecalculateManifest() => ManifestMt = BillsOfLading.Sum(b => b.QuantityMt);
}

public class BillOfLading
{
    public int Id { get; set; }
    public string BlNo { get; set; } = "";
    public string Consignee { get; set; } = "";
    public decimal QuantityMt { get; set; }
    public string FileNo { get; set; } = "";
    public CargoFile? File { get; set; }
}

/// <summary>Client authorisation to release a number of bags from a file.</summary>
public class ReleaseOrder
{
    public string ReleaseOrderNo { get; set; } = "";
    public string FileNo { get; set; } = "";
    public CargoFile? File { get; set; }
    public int AuthorisedBags { get; set; }
    public DateOnly IssuedOn { get; set; }
    public string? Destination { get; set; }
}
