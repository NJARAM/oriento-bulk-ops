using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>
/// Gross profit per vessel. Revenue counts handling and storage as earned (invoiced or not) at each file's
/// own rates; labour is derived from operations at the company's cost rates; other costs are posted against
/// the vessel by category. Reimbursable costs are pass-through and shown apart.
/// </summary>
public class PnlService(AppDbContext db, StockService stock, BillingService billing, TariffService tariffs)
{
    public async Task<List<VesselPnlDto>> GetAllAsync(CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().Include(f => f.Client).Include(f => f.Product).ToListAsync(ct);
        var vesselIds = files.Select(f => f.VesselId).Union(await db.VesselCosts.Select(c => c.VesselId).Distinct().ToListAsync(ct)).ToList();
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).OrderBy(v => v.Name).ToListAsync(ct);
        var result = new List<VesselPnlDto>();
        foreach (var v in vessels)
            result.Add(await BuildAsync(v, files.Where(f => f.VesselId == v.Id).ToList(), ct));
        return result;
    }

    private async Task<VesselPnlDto> BuildAsync(Vessel vessel, List<CargoFile> files, CancellationToken ct)
    {
        var rates = await tariffs.GetDefaultsAsync(ct);
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var bills = await billing.GetSummariesAsync(files, ct);

        var handlingInvoiced = bills.Values.Sum(b => b.HandlingInvoiced);
        var handlingEarned = bills.Values.Sum(b => b.ActualValue);
        var storageInvoiced = bills.Values.Sum(b => b.StorageInvoiced);
        var storageAccrued = bills.Values.Sum(b => b.StorageAccrued);

        var revenue = new List<PnlLineDto>
        {
            new("Handling, invoiced", handlingInvoiced, "Advance and final invoices, less credit notes"),
            new("Handling, earned not yet invoiced", Math.Max(0, handlingEarned - handlingInvoiced), "Actual received MT × the file's rate, less invoiced"),
            new("Storage, invoiced", storageInvoiced, "Storage invoices raised"),
            new("Storage, accrued not yet invoiced", Math.Max(0, storageAccrued - storageInvoiced), "Daily accrual on closing stock after free days"),
        };

        var mt = pos.Values.Sum(p => p.ReceivedMt);
        var bags = pos.Values.Sum(p => p.BagsMade);
        var rebagged = pos.Values.Sum(p => p.RebaggedBags);
        var costs = new List<PnlLineDto>
        {
            new("Discharge labour", Money.R2(mt * rates.DischargeLabourPerMt), $"Auto: {mt:N0} MT × USD {rates.DischargeLabourPerMt:N2}"),
            new("Bagging labour", Money.R2(bags * rates.BaggingLabourPerBag), $"Auto: {bags:N0} bags × USD {rates.BaggingLabourPerBag:N2}"),
            new("Rebagging labour", Money.R2(rebagged * rates.RebaggingLabourPerBag), $"Auto: {rebagged:N0} bags × USD {rates.RebaggingLabourPerBag:N2}"),
        };
        var posted = await db.VesselCosts.AsNoTracking().Include(c => c.CostCategory)
            .Where(c => c.VesselId == vessel.Id).OrderByDescending(c => c.PostedOn).ThenByDescending(c => c.Id).ToListAsync(ct);
        costs.AddRange(posted.GroupBy(c => c.CostCategory!.Name).OrderBy(g => g.Key)
            .Select(g => new PnlLineDto(g.Key, g.Sum(c => c.Amount), "Posted cost entries")));

        var reimb = await db.Reimbursables.AsNoTracking().Where(r => nos.Contains(r.FileNo)).ToListAsync(ct);

        var R = revenue.Sum(x => x.Amount);
        var C = costs.Sum(x => x.Amount);
        return new VesselPnlDto(
            vessel.Id, vessel.Name,
            string.Join(", ", files.Select(f => f.Client!.Name).Distinct()),
            files.Select(f => new PnlFileDto(f.FileNo, f.Product!.Name)).ToList(),
            mt, revenue.Where(x => x.Amount != 0).ToList(), costs.Where(x => x.Amount != 0).ToList(),
            R, C, R - C, R == 0 ? 0 : Math.Round((R - C) / R * 100, 2), mt == 0 ? 0 : Math.Round((R - C) / mt, 2),
            reimb.Sum(r => r.Amount), reimb.Where(r => r.InvoiceNo != null).Sum(r => r.Amount),
            posted.Select(c => c.ToDto(vessel.Name)).ToList());
    }
}

public static class VesselCostMapping
{
    public static VesselCostDto ToDto(this VesselCost c, string vesselName) =>
        new(c.Id, c.VesselId, vesselName, c.CostCategoryId, c.CostCategory?.Name ?? "", c.Description, c.Amount, c.PostedOn);
}
