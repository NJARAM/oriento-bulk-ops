using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>Cargo files (manifest register), their bills of lading and release orders.</summary>
public class FileService(AppDbContext db, IClock clock, NumberService numbers, StockService stock)
{
    public async Task<List<CargoFileDto>> ListAsync(CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).OrderBy(f => f.FileNo).ToListAsync(ct);
        return await ToDtosAsync(files, ct);
    }

    public async Task<CargoFileDto> GetAsync(string fileNo, CancellationToken ct = default)
    {
        var f = await db.Files.AsNoTracking().Include(x => x.BillsOfLading).SingleOrDefaultAsync(x => x.FileNo == fileNo, ct)
                ?? throw DomainException.NotFound($"File {fileNo}");
        return (await ToDtosAsync([f], ct))[0];
    }

    public async Task<SaveFileResult> CreateAsync(SaveFileRequest r, CancellationToken ct = default)
    {
        var bls = await ValidateAsync(r, null, ct);
        var f = new CargoFile
        {
            FileNo = await numbers.NextFileNoAsync(clock.Today, ct),
            Vessel = r.Vessel.Trim(), Voyage = r.Voyage.Trim(), Eta = r.Eta, Client = r.Client.Trim(), Product = r.Product.Trim(),
            BillsOfLading = bls
        };
        f.RecalculateManifest();
        db.Files.Add(f);
        await db.SaveChangesAsync(ct);
        return new SaveFileResult(await GetAsync(f.FileNo, ct), null);
    }

    public async Task<SaveFileResult> UpdateAsync(string fileNo, SaveFileRequest r, CancellationToken ct = default)
    {
        var f = await db.Files.Include(x => x.BillsOfLading).SingleOrDefaultAsync(x => x.FileNo == fileNo, ct)
                ?? throw DomainException.NotFound($"File {fileNo}");
        var bls = await ValidateAsync(r, fileNo, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.FileNo == fileNo).ToListAsync(ct);
        var newQty = bls.Sum(b => b.QuantityMt);
        var manifestChanged = newQty != f.ManifestMt;

        if (invoices.Count > 0 && !string.Equals(f.Client, r.Client.Trim(), StringComparison.Ordinal))
            throw DomainException.Conflict($"{fileNo} already has invoices for {f.Client}. The client can no longer be changed; raise a credit note and open a new file instead.");
        var hasFinal = invoices.Any(i => i.Kind is InvoiceKind.Final or InvoiceKind.CreditNote);
        if (manifestChanged && (f.BaggingClosed || hasFinal))
            throw DomainException.Conflict($"The manifest on {fileNo} is locked because bagging is closed{(hasFinal ? " and final billing is raised" : "")}.");

        string? warning = null;
        var adv = invoices.FirstOrDefault(i => i.Kind == InvoiceKind.Advance);
        if (manifestChanged && adv is not null)
            warning = $"Advance {adv.InvoiceNo} was raised on {adv.BasisMt:N0} MT. The changed manifest is corrected in the final invoice true-up.";

        var oldVessel = f.Vessel;
        var newVessel = r.Vessel.Trim();
        if (oldVessel != newVessel && !await db.Files.AnyAsync(x => x.FileNo != fileNo && x.Vessel == oldVessel, ct))
            await db.VesselCosts.Where(c => c.Vessel == oldVessel).ExecuteUpdateAsync(s => s.SetProperty(c => c.Vessel, newVessel), ct);

        f.Vessel = newVessel;
        f.Voyage = r.Voyage.Trim();
        f.Eta = r.Eta;
        f.Client = r.Client.Trim();
        f.Product = r.Product.Trim();
        db.BillsOfLading.RemoveRange(f.BillsOfLading.Where(b => bls.All(n => n.BlNo != b.BlNo)));
        foreach (var n in bls)
        {
            var existing = f.BillsOfLading.FirstOrDefault(b => b.BlNo == n.BlNo);
            if (existing is null) f.BillsOfLading.Add(n);
            else { existing.Consignee = n.Consignee; existing.QuantityMt = n.QuantityMt; }
        }
        f.ManifestMt = newQty;
        await db.SaveChangesAsync(ct);
        return new SaveFileResult(await GetAsync(fileNo, ct), warning);
    }

    private async Task<List<BillOfLading>> ValidateAsync(SaveFileRequest r, string? fileNo, CancellationToken ct)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(r.Vessel)) errors.Add("Vessel is required");
        if (string.IsNullOrWhiteSpace(r.Voyage)) errors.Add("Voyage is required");
        if (string.IsNullOrWhiteSpace(r.Client)) errors.Add("Client is required");
        if (string.IsNullOrWhiteSpace(r.Product)) errors.Add("Product is required");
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
        var taken = await db.BillsOfLading.AsNoTracking()
            .Where(b => seen.Contains(b.BlNo) && b.FileNo != fileNo)
            .Select(b => new { b.BlNo, b.FileNo }).ToListAsync(ct);
        errors.AddRange(taken.Select(t => $"BL {t.BlNo} is already on file {t.FileNo}"));

        if (errors.Count > 0) throw new DomainException(string.Join("\n", errors), code: null);
        return r.BillsOfLading.Select(b => new BillOfLading
        {
            BlNo = b.BlNo.Trim(),
            Consignee = string.IsNullOrWhiteSpace(b.Consignee) ? r.Client.Trim() : b.Consignee.Trim(),
            QuantityMt = b.QuantityMt
        }).ToList();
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
            return new CargoFileDto(f.FileNo, f.Vessel, f.Voyage, f.Eta, f.Client, f.Product, f.ManifestMt, f.DischargedMt, received,
                f.DischargeDone, f.BaggingClosed, f.FirstReceiptOn, f.StatusLabel(received), hasInv, f.BaggingClosed || hasFinal,
                f.BillsOfLading.OrderBy(b => b.BlNo).Select(b => b.ToDto()).ToList());
        }).ToList();
    }

    // ---------- release orders ----------
    public async Task<List<ReleaseOrderDto>> ListReleaseOrdersAsync(string? fileNo, CancellationToken ct = default)
    {
        var q = db.ReleaseOrders.AsNoTracking();
        if (fileNo is not null) q = q.Where(r => r.FileNo == fileNo);
        var ros = await q.OrderBy(r => r.FileNo).ThenBy(r => r.ReleaseOrderNo).ToListAsync(ct);
        var released = await stock.ReleasedBagsAsync(ros.Select(r => r.ReleaseOrderNo).ToList(), ct);
        return ros.Select(r =>
        {
            var used = released.GetValueOrDefault(r.ReleaseOrderNo);
            return new ReleaseOrderDto(r.ReleaseOrderNo, r.FileNo, r.AuthorisedBags, used, r.AuthorisedBags - used, r.IssuedOn, r.Destination);
        }).ToList();
    }

    public async Task<ReleaseOrderDto> CreateReleaseOrderAsync(string fileNo, CreateReleaseOrderRequest r, CancellationToken ct = default)
    {
        if (!await db.Files.AnyAsync(f => f.FileNo == fileNo, ct)) throw DomainException.NotFound($"File {fileNo}");
        var no = string.IsNullOrWhiteSpace(r.ReleaseOrderNo)
            ? $"RO-{fileNo[^4..]}-{await numbers.NextAsync(Sequences.ReleaseOrder, ct):000}"
            : r.ReleaseOrderNo.Trim();
        if (await db.ReleaseOrders.AnyAsync(x => x.ReleaseOrderNo == no, ct)) throw DomainException.Conflict($"Release order {no} already exists.");
        db.ReleaseOrders.Add(new ReleaseOrder { ReleaseOrderNo = no, FileNo = fileNo, AuthorisedBags = r.AuthorisedBags, IssuedOn = clock.Today, Destination = r.Destination?.Trim() });
        await db.SaveChangesAsync(ct);
        return (await ListReleaseOrdersAsync(fileNo, ct)).Single(x => x.ReleaseOrderNo == no);
    }
}
