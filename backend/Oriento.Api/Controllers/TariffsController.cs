using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>
/// Tariffs per file (what billing, storage and tolerance use), and the defaults copied into new files
/// together with the company's direct-cost rates.
/// </summary>
[Route("api/tariffs")]
[Authorize(Policy = Permissions.Staff)]
public class TariffsController(AppDbContext db) : ApiControllerBase
{
    // ---------- per file ----------
    [HttpGet("files")]
    public async Task<List<FileTariffDto>> Files(CancellationToken ct)
    {
        var files = await db.Files.AsNoTracking().WithDetails().OrderByDescending(f => f.FileNo).ToListAsync(ct);
        var defaults = await LoadDefaultsAsync(ct);
        var invoiced = await InvoiceFlagsAsync(files.Select(f => f.FileNo).ToList(), ct);
        return files.Select(f => ToDto(f, f.Tariff ?? FileTariff.FromDefaults(f.FileNo, defaults), invoiced.GetValueOrDefault(f.FileNo))).ToList();
    }

    [HttpGet("files/{fileNo}")]
    public async Task<FileTariffDto> File(string fileNo, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().WithDetails().SingleOrDefaultAsync(x => x.FileNo == fileNo, ct) ?? throw DomainException.NotFound($"File {fileNo}");
        var flags = (await InvoiceFlagsAsync([fileNo], ct)).GetValueOrDefault(fileNo);
        return ToDto(f, f.Tariff ?? FileTariff.FromDefaults(fileNo, await LoadDefaultsAsync(ct)), flags);
    }

    /// <summary>
    /// Saves a file's tariff. Once the advance is raised its percentage and basis are fixed; once final billing
    /// is raised the handling rate and true-up are fixed too. Storage rate and free days apply to the whole stay.
    /// </summary>
    [HttpPut("files/{fileNo}")]
    [Authorize(Policy = Permissions.ManageTariffs)]
    public async Task<FileTariffDto> SaveFile(string fileNo, SaveFileTariffRequest r, CancellationToken ct)
    {
        var f = await db.Files.WithDetails().SingleOrDefaultAsync(x => x.FileNo == fileNo, ct) ?? throw DomainException.NotFound($"File {fileNo}");
        var size = await db.BagSizes.AsNoTracking().SingleOrDefaultAsync(b => b.Id == r.DefaultBagSizeId, ct) ?? throw new DomainException("Choose a bag size.");
        var flags = (await InvoiceFlagsAsync([fileNo], ct)).GetValueOrDefault(fileNo);
        var t = f.Tariff;
        if (t is null) { t = FileTariff.FromDefaults(fileNo, await LoadDefaultsAsync(ct)); db.FileTariffs.Add(t); }

        if (flags.Advance && (r.AdvancePct != t.AdvancePct || r.AdvanceBasis != t.AdvanceBasis))
            throw DomainException.Conflict($"The advance on {fileNo} is already invoiced, so its percentage and basis can no longer change.");
        if (flags.Final && (r.HandlingRate != t.HandlingRate || r.TrueUp != t.TrueUp))
            throw DomainException.Conflict($"Final billing on {fileNo} is already raised, so the handling rate can no longer change.");

        t.HandlingRate = r.HandlingRate;
        t.AdvancePct = r.AdvancePct;
        t.AdvanceBasis = r.AdvanceBasis;
        t.TrueUp = r.TrueUp;
        t.StorageRate = r.StorageRate;
        t.FreeDays = r.FreeDays;
        t.TolerancePct = r.TolerancePct;
        t.DefaultBagSizeId = size.Id;
        await db.SaveChangesAsync(ct);
        return ToDto(f, t, flags);
    }

    // ---------- defaults & company cost rates ----------
    [HttpGet("defaults")]
    public async Task<TariffDefaultsDto> Defaults(CancellationToken ct) => ToDto(await LoadDefaultsAsync(ct));

    [HttpPut("defaults")]
    [Authorize(Policy = Permissions.ManageTariffs)]
    public async Task<TariffDefaultsDto> SaveDefaults(TariffDefaultsDto d, CancellationToken ct)
    {
        if (!await db.BagSizes.AnyAsync(b => b.Id == d.DefaultBagSizeId, ct)) throw new DomainException("Choose a bag size.");
        var t = await db.Tariffs.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (t is null) { t = new Tariff(); db.Tariffs.Add(t); }
        t.HandlingRate = d.HandlingRate;
        t.AdvancePct = d.AdvancePct;
        t.AdvanceBasis = d.AdvanceBasis;
        t.TrueUp = d.TrueUp;
        t.StorageRate = d.StorageRate;
        t.FreeDays = d.FreeDays;
        t.TolerancePct = d.TolerancePct;
        t.DefaultBagSizeId = d.DefaultBagSizeId;
        t.DischargeLabourPerMt = d.DischargeLabourPerMt;
        t.BaggingLabourPerBag = d.BaggingLabourPerBag;
        t.RebaggingLabourPerBag = d.RebaggingLabourPerBag;
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    private async Task<Tariff> LoadDefaultsAsync(CancellationToken ct) =>
        await db.Tariffs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct)
        ?? new Tariff { DefaultBagSizeId = await db.BagSizes.OrderBy(b => b.Kg == 50 ? 0 : 1).Select(b => b.Id).FirstOrDefaultAsync(ct) };

    private async Task<Dictionary<string, (bool Advance, bool Final)>> InvoiceFlagsAsync(List<string> nos, CancellationToken ct) =>
        (await db.Invoices.AsNoTracking().Where(i => nos.Contains(i.FileNo)).Select(i => new { i.FileNo, i.Kind }).ToListAsync(ct))
        .GroupBy(i => i.FileNo)
        .ToDictionary(g => g.Key, g => (g.Any(i => i.Kind == InvoiceKind.Advance), g.Any(i => i.Kind is InvoiceKind.Final or InvoiceKind.CreditNote)));

    private static FileTariffDto ToDto(CargoFile f, FileTariff t, (bool Advance, bool Final) flags) =>
        new(f.FileNo, f.Client?.Name ?? "", f.Vessel?.Name ?? "", f.Voyage, f.Product?.Name ?? "", flags.Advance, flags.Final,
            t.HandlingRate, t.AdvancePct, t.AdvanceBasis, t.TrueUp, t.StorageRate, t.FreeDays, t.TolerancePct, t.DefaultBagSizeId);

    private static TariffDefaultsDto ToDto(Tariff t) => new(t.HandlingRate, t.AdvancePct, t.AdvanceBasis, t.TrueUp, t.StorageRate, t.FreeDays,
        t.TolerancePct, t.DefaultBagSizeId, t.DischargeLabourPerMt, t.BaggingLabourPerBag, t.RebaggingLabourPerBag);
}

/// <summary>Active master-data entries for drop-down lists.</summary>
[Route("api/lookups")]
[Authorize(Policy = Permissions.Staff)]
public class LookupsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<LookupsDto> Get(CancellationToken ct) => new(
        await db.Clients.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.Products.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.Vessels.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.CostCategories.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.BagSizes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Kg).Select(x => new BagSizeOptionDto(x.Id, x.Name, x.Kg)).ToListAsync(ct),
        await db.DocumentTypes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct));
}
