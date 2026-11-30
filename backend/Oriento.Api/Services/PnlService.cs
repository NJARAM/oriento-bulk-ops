using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>
/// Gross profit per vessel call. Revenue counts handling and storage as earned (invoiced or not);
/// labour is derived from operations; other costs are posted against the vessel.
/// Reimbursable costs are pass-through and shown apart, so they do not distort revenue or margin.
/// </summary>
public class PnlService(AppDbContext db, StockService stock, BillingService billing, TariffService tariffs)
{
    public async Task<List<VesselPnlDto>> GetAllAsync(CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().ToListAsync(ct);
        var result = new List<VesselPnlDto>();
        foreach (var v in files.Select(f => f.Vessel).Distinct().OrderBy(v => v))
            result.Add(await BuildAsync(v, files.Where(f => f.Vessel == v).ToList(), ct));
        return result;
    }

    public async Task<VesselPnlDto> GetAsync(string vessel, CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().Where(f => f.Vessel == vessel).ToListAsync(ct);
        if (files.Count == 0 && !await db.VesselCosts.AnyAsync(c => c.Vessel == vessel, ct))
            throw DomainException.NotFound($"Vessel {vessel}");
        return await BuildAsync(vessel, files, ct);
    }

    private async Task<VesselPnlDto> BuildAsync(string vessel, List<CargoFile> files, CancellationToken ct)
    {
        var t = await tariffs.GetAsync(ct);
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var bills = await billing.GetSummariesAsync(files, ct);

        var handlingInvoiced = bills.Values.Sum(b => b.HandlingInvoiced);
        var handlingEarned = files.Sum(f => Money.R2(pos[f.FileNo].ReceivedMt * t.HandlingRate));
        var storageInvoiced = bills.Values.Sum(b => b.StorageInvoiced);
        var storageAccrued = bills.Values.Sum(b => b.StorageAccrued);

        var revenue = new List<PnlLineDto>
        {
            new("Handling, invoiced", handlingInvoiced, "Advance and final invoices, less credit notes"),
            new("Handling, earned not yet invoiced", Math.Max(0, handlingEarned - handlingInvoiced), "Actual received MT × rate, less invoiced"),
            new("Storage, invoiced", storageInvoiced, "Storage invoices raised"),
            new("Storage, accrued not yet invoiced", Math.Max(0, storageAccrued - storageInvoiced), "Daily accrual on closing stock after free days"),
        };

        var mt = pos.Values.Sum(p => p.ReceivedMt);
        var bags = pos.Values.Sum(p => p.BagsMade);
        var rebagged = pos.Values.Sum(p => p.RebaggedBags);
        var costs = new List<PnlLineDto>
        {
            new("Discharge labour", Money.R2(mt * t.DischargeLabourPerMt), $"Auto: {mt:N0} MT × USD {t.DischargeLabourPerMt:N2}"),
            new("Bagging labour", Money.R2(bags * t.BaggingLabourPerBag), $"Auto: {bags:N0} bags × USD {t.BaggingLabourPerBag:N2}"),
            new("Rebagging labour", Money.R2(rebagged * t.RebaggingLabourPerBag), $"Auto: {rebagged:N0} bags × USD {t.RebaggingLabourPerBag:N2}"),
        };
        var posted = await db.VesselCosts.AsNoTracking().Where(c => c.Vessel == vessel).OrderByDescending(c => c.PostedOn).ToListAsync(ct);
        costs.AddRange(posted.GroupBy(c => c.Category).Select(g => new PnlLineDto(g.Key, g.Sum(c => c.Amount), "Posted cost entries")));

        var reimb = await db.Reimbursables.AsNoTracking().Where(r => nos.Contains(r.FileNo)).ToListAsync(ct);

        var R = revenue.Sum(x => x.Amount);
        var C = costs.Sum(x => x.Amount);
        return new VesselPnlDto(
            vessel,
            string.Join(", ", files.Select(f => f.Client).Distinct()),
            files.Select(f => new PnlFileDto(f.FileNo, f.Product)).ToList(),
            mt, revenue.Where(x => x.Amount != 0).ToList(), costs.Where(x => x.Amount != 0).ToList(),
            R, C, R - C, R == 0 ? 0 : Math.Round((R - C) / R * 100, 2), mt == 0 ? 0 : Math.Round((R - C) / mt, 2),
            reimb.Sum(r => r.Amount), reimb.Where(r => r.InvoiceNo != null).Sum(r => r.Amount),
            posted.Select(c => new VesselCostDto(c.Id, c.Vessel, c.Category, c.Description, c.Amount, c.PostedOn)).ToList());
    }
}
