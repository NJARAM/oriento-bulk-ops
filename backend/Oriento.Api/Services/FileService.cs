using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>
/// Cargo files (manifest register) and their bills of lading. Each new file gets its tariff from the defaults straight
/// away, so billing is active as soon as the manifest is saved; agreed rates are then adjusted under Tariffs.
/// </summary>
public class FileService(AppDbContext db, IClock clock, NumberService numbers, StockService stock, TariffService tariffs)
{
    public async Task<List<CargoFileDto>> ListAsync(CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().WithDetails().OrderBy(f => f.FileNo).ToListAsync(ct);
        return await ToDtosAsync(files, ct);
    }

    public async Task<CargoFileDto> GetAsync(string fileNo, CancellationToken ct = default)
    {
        var f = await db.Files.AsNoTracking().WithDetails().SingleOrDefaultAsync(x => x.FileNo == fileNo, ct)
                ?? throw DomainException.NotFound($"File {fileNo}");
        return (await ToDtosAsync([f], ct))[0];
    }

    public async Task<SaveFileResult> CreateAsync(SaveFileRequest r, string user, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(r.Destination)) throw new DomainException("Enter the cargo destination");
        var (bls, vessel) = await ValidateAsync(r, null, ct);
        var defaults = await tariffs.GetDefaultsAsync(ct);
        var no = await numbers.NextFileNoAsync(clock.Today, ct);
        var tariff = FileTariff.FromDefaults(no, defaults);
        tariff.CreatedBy = user;
        var f = new CargoFile
        {
            FileNo = no, Vessel = vessel, VesselId = vessel.Id, Voyage = r.Voyage.Trim(), Eta = r.Eta,
            ClientId = r.ClientId, ProductId = r.ProductId, Destination = r.Destination.Trim(), BillsOfLading = bls, Tariff = tariff
        };
        f.RecalculateManifest();
        db.Files.Add(f);
        await db.SaveChangesAsync(ct);
        return new SaveFileResult(await GetAsync(f.FileNo, ct),
            "Billing is active at the default rates. Change the agreed rates under Tariffs before raising the advance if they differ.");
    }

    public async Task<SaveFileResult> UpdateAsync(string fileNo, SaveFileRequest r, CancellationToken ct = default)
    {
        var f = await db.Files.Include(x => x.BillsOfLading).Include(x => x.Client).SingleOrDefaultAsync(x => x.FileNo == fileNo, ct)
                ?? throw DomainException.NotFound($"File {fileNo}");
        // Files opened before destinations were captured may stay blank; once set, a destination cannot be cleared.
        if (string.IsNullOrWhiteSpace(r.Destination) && f.Destination is not null) throw new DomainException("Enter the cargo destination");
        var (bls, vessel) = await ValidateAsync(r, f, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.FileNo == fileNo).ToListAsync(ct);
        var newQty = bls.Sum(b => b.QuantityMt);
        var manifestChanged = newQty != f.ManifestMt;

        if (invoices.Count > 0 && f.ClientId != r.ClientId)
            throw DomainException.Conflict($"{fileNo} already has invoices for {f.Client!.Name}. The client can no longer be changed; raise a credit note and open a new file instead.");
        var hasFinal = invoices.Any(i => i.Kind is InvoiceKind.Final or InvoiceKind.CreditNote);
        if (manifestChanged && (f.BaggingClosed || hasFinal))
            throw DomainException.Conflict($"The manifest on {fileNo} is locked because bagging is closed{(hasFinal ? " and final billing is raised" : "")}.");

        string? warning = null;
        var adv = invoices.FirstOrDefault(i => i.Kind == InvoiceKind.Advance);
        if (manifestChanged && adv is not null)
            warning = $"Advance {adv.InvoiceNo} was raised on {adv.BasisMt:N0} MT. The changed manifest is corrected in the final invoice true-up.";

        f.VesselId = vessel.Id;
        f.Voyage = r.Voyage.Trim();
        f.Eta = r.Eta;
        f.ClientId = r.ClientId;
        f.ProductId = r.ProductId;
        f.Destination = string.IsNullOrWhiteSpace(r.Destination) ? null : r.Destination.Trim();
        db.BillsOfLading.RemoveRange(f.BillsOfLading.Where(b => bls.All(n => n.BlNo != b.BlNo)));
        foreach (var n in bls)
        {
            var existing = f.BillsOfLading.FirstOrDefault(b => b.BlNo == n.BlNo);
            if (existing is null) f.BillsOfLading.Add(n);
            else existing.QuantityMt = n.QuantityMt;
        }
        f.ManifestMt = newQty;
        await db.SaveChangesAsync(ct);
        return new SaveFileResult(await GetAsync(fileNo, ct), warning);
    }

    private async Task<(List<BillOfLading> Bls, Vessel Vessel)> ValidateAsync(SaveFileRequest r, CargoFile? existing, CancellationToken ct)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(r.Vessel)) errors.Add("Vessel is required");
        if (string.IsNullOrWhiteSpace(r.Voyage)) errors.Add("Voyage is required");

        // An inactive client or product may stay on a file that already uses it, but cannot be chosen anew.
        var client = await db.Clients.AsNoTracking().SingleOrDefaultAsync(c => c.Id == r.ClientId, ct);
        if (client is null) errors.Add("Choose a client");
        else if (!client.IsActive && existing?.ClientId != client.Id) errors.Add($"Client {client.Name} is inactive");
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == r.ProductId, ct);
        if (product is null) errors.Add("Choose a product");
        else if (!product.IsActive && existing?.ProductId != product.Id) errors.Add($"Product {product.Name} is inactive");
        if (r.BillsOfLading.Count == 0) errors.Add("Add at least one BL");

        var seen = new HashSet<string>();
        for (var i = 0; i < r.BillsOfLading.Count; i++)
        {
            var b = r.BillsOfLading[i];
            var no = b.BlNo?.Trim() ?? "";
            if (no.Length == 0) errors.Add($"BL line {i + 1}: BL number is required");
            else if (!seen.Add(no)) errors.Add($"BL {no} appears twice on this file");
            if (b.QuantityMt <= 0) errors.Add($"BL line {i + 1}: quantity must be above zero");
        }
        var fileNo = existing?.FileNo;
        var taken = await db.BillsOfLading.AsNoTracking()
            .Where(b => seen.Contains(b.BlNo) && b.FileNo != fileNo)
            .Select(b => new { b.BlNo, b.FileNo }).ToListAsync(ct);
        errors.AddRange(taken.Select(t => $"BL {t.BlNo} is already on file {t.FileNo}"));
        if (errors.Count > 0) throw new DomainException(string.Join("\n", errors));

        var vessel = await ResolveVesselAsync(r.Vessel, ct);
        var bls = r.BillsOfLading.Select(b => new BillOfLading { BlNo = b.BlNo.Trim(), QuantityMt = b.QuantityMt }).ToList();
        return (bls, vessel);
    }

    /// <summary>Finds the vessel by name (case-insensitive) or adds it to the vessel list.</summary>
    private async Task<Vessel> ResolveVesselAsync(string name, CancellationToken ct)
    {
        var clean = name.Trim();
        var v = await db.Vessels.SingleOrDefaultAsync(x => x.Name.ToLower() == clean.ToLower(), ct);
        if (v is not null)
        {
            if (!v.IsActive) throw new DomainException($"Vessel {v.Name} is inactive. Reactivate it under Master data to use it.");
            return v;
        }
        v = new Vessel { Name = clean };
        db.Vessels.Add(v);
        await db.SaveChangesAsync(ct);
        return v;
    }

    private async Task<List<CargoFileDto>> ToDtosAsync(List<CargoFile> files, CancellationToken ct)
    {
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var invoiced = await db.Invoices.AsNoTracking().Where(i => nos.Contains(i.FileNo))
            .GroupBy(i => i.FileNo).Select(g => new { g.Key, Final = g.Any(i => i.Kind == InvoiceKind.Final || i.Kind == InvoiceKind.CreditNote) })
            .ToDictionaryAsync(x => x.Key, x => x.Final, ct);
        return files.Select(f =>
        {
            var received = pos.GetValueOrDefault(f.FileNo)?.ReceivedMt ?? 0;
            var hasInv = invoiced.TryGetValue(f.FileNo, out var hasFinal);
            return new CargoFileDto(f.FileNo, f.VesselId, f.Vessel?.Name ?? "", f.Voyage, f.Eta,
                f.ClientId, f.Client?.Name ?? "", f.ProductId, f.Product?.Name ?? "", f.Destination,
                f.ManifestMt, f.DischargedMt, received, f.DischargeDone, f.BaggingClosed, f.FirstReceiptOn,
                f.StatusLabel(received), hasInv, f.BaggingClosed || hasFinal,
                f.BillsOfLading.OrderBy(b => b.BlNo).Select(b => b.ToDto()).ToList());
        }).ToList();
    }
}
