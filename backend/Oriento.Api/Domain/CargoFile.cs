namespace Oriento.Api.Domain;

/// <summary>
/// A cargo file opened by the documentation officer for one consignment on one vessel call.
/// Its file number is the key used by receiving, bagging, billing and dispatch.
/// </summary>
public class CargoFile
{
    public string FileNo { get; set; } = "";
    public int VesselId { get; set; }
    public Vessel? Vessel { get; set; }
    public string Voyage { get; set; } = "";
    public DateOnly Eta { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    /// <summary>Where the cargo goes after the terminal (town, country or consignee site), captured when the file is opened.</summary>
    public string? Destination { get; set; }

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
    public FileTariff? Tariff { get; set; }

    public void RecalculateManifest() => ManifestMt = BillsOfLading.Sum(b => b.QuantityMt);
}

public class BillOfLading
{
    public int Id { get; set; }
    public string BlNo { get; set; } = "";
    public decimal QuantityMt { get; set; }
    public string FileNo { get; set; } = "";
    public CargoFile? File { get; set; }
}

/// <summary>
/// The rates agreed for one file. Created from <see cref="Tariff"/> defaults when the file is opened;
/// billing, storage and dispatch tolerance always use these values.
/// </summary>
public class FileTariff
{
    public string FileNo { get; set; } = "";
    public decimal HandlingRate { get; set; }
    public int AdvancePct { get; set; }
    public AdvanceBasis AdvanceBasis { get; set; }
    public bool TrueUp { get; set; }
    public decimal StorageRate { get; set; }
    public int FreeDays { get; set; }
    public decimal TolerancePct { get; set; }
    public int DefaultBagSizeId { get; set; }
    public BagSize? DefaultBagSize { get; set; }

    /// <summary>Set inactive automatically once the file is fully dispatched (bagging closed, no stock left).</summary>
    public bool IsActive { get; set; } = true;
    public DateOnly? InactivatedOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }

    public static FileTariff FromDefaults(string fileNo, Tariff d) => new()
    {
        FileNo = fileNo, HandlingRate = d.HandlingRate, AdvancePct = d.AdvancePct, AdvanceBasis = d.AdvanceBasis,
        TrueUp = d.TrueUp, StorageRate = d.StorageRate, FreeDays = d.FreeDays, TolerancePct = d.TolerancePct,
        DefaultBagSizeId = d.DefaultBagSizeId
    };
}
