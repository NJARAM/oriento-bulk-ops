using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

public class DashboardService(AppDbContext db, IClock clock, StockService stock, BillingService billing, TariffService tariffs)
{
    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var t = await tariffs.GetAsync(ct);
        var files = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).OrderBy(f => f.FileNo).ToListAsync(ct);
        var pos = await stock.GetPositionsAsync(files.Select(f => f.FileNo).ToList(), ct);
        var bills = await billing.GetSummariesAsync(files, ct);

        var alerts = new List<AlertDto>();
        var pendIn = await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.In, ct);
        var pendOut = await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.Out, ct);
        if (pendIn + pendOut > 0) alerts.Add(new("warn", $"Weighbridge: {pendIn} inbound and {pendOut} outbound tickets awaiting confirmation"));

        decimal ready = 0;
        foreach (var f in files)
        {
            var b = bills[f.FileNo];
            var p = pos[f.FileNo];
            if (b.CanRaiseAdvance) { ready += b.AdvanceAmount; alerts.Add(new("warn", $"{f.FileNo}: advance invoice ({t.AdvancePct}%) not yet raised")); }
            if (b.CanRaiseFinal)
            {
                ready += Math.Max(0, b.FinalAmount);
                alerts.Add(new("warn", b.FinalIsCreditNote
                    ? $"{f.FileNo}: bagging closed, final billing is a credit note of USD {-b.FinalAmount:N2}"
                    : $"{f.FileNo}: bagging closed, final invoice ready to raise"));
            }
            if (b.CanRaiseStorage) { ready += b.StorageOutstanding; alerts.Add(new("info", $"{f.FileNo}: USD {b.StorageOutstanding:N2} storage accrued and not invoiced")); }
            if (!p.Reconciles) alerts.Add(new("warn", $"{f.FileNo}: stock does not reconcile by {p.ReconDiffMt:N2} MT"));
            if (f.ManifestMt > 0 && f.DischargeDone && Math.Abs(p.ReceivedMt - f.ManifestMt) / f.ManifestMt > t.TolerancePct / 100)
                alerts.Add(new("info", $"{f.FileNo}: received {p.ReceivedMt:N0} MT vs manifest {f.ManifestMt:N0} MT ({(p.ReceivedMt - f.ManifestMt) / f.ManifestMt * 100:N2}%)"));
        }

        var latest = await db.Tickets.AsNoTracking().OrderByDescending(x => x.WeighedAt).Take(5).ToListAsync(ct);
        var byNo = files.ToDictionary(f => f.FileNo);

        return new DashboardDto(
            clock.Today,
            files.Sum(f => f.DischargedMt), files.Sum(f => f.ManifestMt),
            pos.Values.Sum(p => p.BulkOnHandMt), pos.Values.Sum(p => p.BagsOnHand), t.BagKg,
            Money.R2(ready),
            files.Select(f =>
            {
                var p = pos[f.FileNo];
                return new FileProgressDto(f.FileNo, f.Vessel, f.Client, f.Product, f.ManifestMt, p.ReceivedMt, p.DispatchedMt, p.BaggedOnHandMt, p.BulkOnHandMt);
            }).ToList(),
            alerts,
            latest.Select(x => x.ToDto(byNo.GetValueOrDefault(x.FileNo), t)).ToList());
    }
}

public class PortalService(AppDbContext db, StockService stock)
{
    public async Task<string[]> ClientsAsync(CancellationToken ct = default) =>
        await db.Files.AsNoTracking().Select(f => f.Client).Distinct().OrderBy(c => c).ToArrayAsync(ct);

    public async Task<PortalDto> GetAsync(string client, CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).Where(f => f.Client == client).OrderBy(f => f.FileNo).ToListAsync(ct);
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var inv = (await db.Invoices.AsNoTracking().Where(i => nos.Contains(i.FileNo)).OrderBy(i => i.IssuedOn).ToListAsync(ct)).ToLookup(i => i.FileNo);
        var docs = (await db.Documents.AsNoTracking().Where(d => nos.Contains(d.FileNo)).OrderByDescending(d => d.UploadedAt).ToListAsync(ct)).ToLookup(d => d.FileNo);

        return new PortalDto(client, files.Select(f =>
        {
            var p = pos[f.FileNo];
            var steps = new (string Label, bool Done)[]
            {
                ("Vessel arrived", f.ManifestMt > 0 && p.ReceivedMt > 0 || f.DischargedMt > 0),
                ("Discharging", p.ReceivedMt > 0), ("Received", f.DischargeDone), ("Bagging", p.BagsMade > 0),
                ("Bagging closed", f.BaggingClosed), ("Dispatching", p.BagsOut > 0 || p.BulkOutMt > 0)
            };
            var last = Array.FindLastIndex(steps, s => s.Done);
            return new PortalFileDto(f.FileNo, f.Product, f.Vessel, f.BillsOfLading.Select(b => b.BlNo).ToList(),
                steps.Select((s, i) => new MilestoneDto(s.Label, i < last ? "done" : i == last ? "current" : "todo")).ToList(),
                f.ManifestMt, p.ReceivedMt, p.BagsOnHand, p.BulkOnHandMt, p.DispatchedMt, p.StorageAccrued,
                inv[f.FileNo].Select(i => i.ToDto()).ToList(), docs[f.FileNo].Select(d => d.ToDto()).ToList());
        }).ToList());
    }
}
