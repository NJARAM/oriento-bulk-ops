using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>
/// The tariff register: one tariff per file, created explicitly, used by billing, storage and dispatch tolerance.
/// A tariff turns inactive automatically when its file is fully dispatched. Also the defaults that pre-fill a
/// new tariff, and the company's direct-cost rates.
/// </summary>
[Route("api/tariffs")]
[Authorize(Policy = Permissions.Staff)]
public class TariffsController(AppDbContext db, TariffStatusService tariffStatus) : ApiControllerBase
{
    // ---------- register ----------
    [HttpGet("files")]
    public async Task<List<FileTariffDto>> List(CancellationToken ct)
    {
        await tariffStatus.RefreshAsync(null, ct);
        var tariffs = await db.FileTariffs.AsNoTracking().Include(t => t.DefaultBagSize).ToListAsync(ct);
        var nos = tariffs.Select(t => t.FileNo).ToList();
        var files = await db.Files.AsNoTracking().WithDetails().Where(f => nos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, ct);
        var flags = await InvoiceFlagsAsync(nos, ct);
        return tariffs
            .OrderByDescending(t => t.IsActive).ThenByDescending(t => t.FileNo)
            .Select(t => ToDto(files[t.FileNo], t, flags.GetValueOrDefault(t.FileNo))).ToList();
    }

    /// <summary>Files that do not have a tariff yet: the choices for a new tariff.</summary>
    [HttpGet("available-files")]
    public async Task<List<TariffableFileDto>> AvailableFiles(CancellationToken ct) =>
        await db.Files.AsNoTracking()
            .Where(f => !db.FileTariffs.Any(t => t.FileNo == f.FileNo))
            .OrderByDescending(f => f.FileNo)
            .Select(f => new TariffableFileDto(f.FileNo, f.Client!.Name, f.Vessel!.Name, f.Voyage, f.Product!.Name))
            .ToListAsync(ct);

    [HttpPost("files")]
    [Authorize(Policy = Permissions.ManageTariffs)]
    public async Task<ActionResult<FileTariffDto>> Create(CreateFileTariffRequest r, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().WithDetails().SingleOrDefaultAsync(x => x.FileNo == r.FileNo, ct) ?? throw DomainException.NotFound($"File {r.FileNo}");
        if (await db.FileTariffs.AnyAsync(t => t.FileNo == r.FileNo, ct))
            throw DomainException.Conflict($"{r.FileNo} already has a tariff. Edit it in the register instead.");
        var size = await db.BagSizes.AsNoTracking().SingleOrDefaultAsync(b => b.Id == r.DefaultBagSizeId, ct) ?? throw new DomainException("Choose a bag size.");

        var t = new FileTariff
        {
            FileNo = r.FileNo, HandlingRate = r.HandlingRate, AdvancePct = r.AdvancePct, AdvanceBasis = r.AdvanceBasis, TrueUp = r.TrueUp,
            StorageRate = r.StorageRate, FreeDays = r.FreeDays, TolerancePct = r.TolerancePct, DefaultBagSizeId = size.Id,
            CreatedBy = CurrentUser
        };
        db.FileTariffs.Add(t);
        await db.SaveChangesAsync(ct);
        await tariffStatus.RefreshAsync([r.FileNo], ct);
        t.DefaultBagSize = size;
        return CreatedAtAction(nameof(List), ToDto(f, t, default));
    }

    /// <summary>
    /// Edits a tariff. Inactive (fully dispatched) tariffs are closed. Once the advance is invoiced its % and basis
    /// are fixed; once final billing is raised the handling rate and true-up are fixed too.
    /// </summary>
    [HttpPut("files/{fileNo}")]
    [Authorize(Policy = Permissions.ManageTariffs)]
    public async Task<FileTariffDto> Update(string fileNo, SaveFileTariffRequest r, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().WithDetails().SingleOrDefaultAsync(x => x.FileNo == fileNo, ct) ?? throw DomainException.NotFound($"File {fileNo}");
        var t = await db.FileTariffs.Include(x => x.DefaultBagSize).SingleOrDefaultAsync(x => x.FileNo == fileNo, ct)
                ?? throw DomainException.NotFound($"The tariff for {fileNo}");
        if (!t.IsActive) throw DomainException.Conflict($"The tariff for {fileNo} is inactive because the file is fully dispatched. It can no longer be changed.");
        var size = await db.BagSizes.SingleOrDefaultAsync(b => b.Id == r.DefaultBagSizeId, ct) ?? throw new DomainException("Choose a bag size.");
        var flags = (await InvoiceFlagsAsync([fileNo], ct)).GetValueOrDefault(fileNo);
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
        t.DefaultBagSize = size;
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
            t.HandlingRate, t.AdvancePct, t.AdvanceBasis, t.TrueUp, t.StorageRate, t.FreeDays, t.TolerancePct,
            t.DefaultBagSizeId, t.DefaultBagSize?.Name ?? "", t.IsActive, t.InactivatedOn, t.CreatedAt, t.CreatedBy);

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
        await db.DocumentTypes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.PortCharges.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).Select(x => new OptionDto(x.Id, x.Name)).ToListAsync(ct),
        // Destinations already typed on files, offered as suggestions on the file form.
        await db.Files.AsNoTracking().Where(f => f.Destination != null).Select(f => f.Destination!).Distinct().OrderBy(d => d).ToListAsync(ct));
}
