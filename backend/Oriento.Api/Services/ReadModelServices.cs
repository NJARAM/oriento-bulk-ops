using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

public class DashboardService(AppDbContext db, IClock clock, StockService stock, BillingService billing)
{
    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var files = await db.Files.AsNoTracking().WithDetails().OrderBy(f => f.FileNo).ToListAsync(ct);
        var pos = await stock.GetPositionsAsync(files.Select(f => f.FileNo).ToList(), ct);
        var bills = await billing.GetSummariesAsync(files, ct);

        var alerts = new List<AlertDto>();
        var pendIn = await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.In, ct);
        var pendOut = await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.Out, ct);
        if (pendIn + pendOut > 0) alerts.Add(new("warn", $"Weighbridge: {pendIn} inbound and {pendOut} outbound tickets awaiting confirmation"));
        var pendBagging = await db.BaggingEntries.CountAsync(x => x.Status == ApprovalStatus.Pending, ct);
        if (pendBagging > 0) alerts.Add(new("warn", $"Stock control: {pendBagging} bagging entr{(pendBagging == 1 ? "y" : "ies")} awaiting approval"));
        var pendInvoices = await db.InvoiceRequests.CountAsync(x => x.Status == ApprovalStatus.Pending, ct);
        if (pendInvoices > 0) alerts.Add(new("warn", $"Billing: {pendInvoices} invoice request{(pendInvoices == 1 ? "" : "s")} awaiting approval"));

        var readyByFile = new Dictionary<string, decimal>();
        foreach (var f in files)
        {
            var b = bills[f.FileNo];
            var p = pos[f.FileNo];
            decimal ready = 0;
            if (b.CanRaiseAdvance) { ready += b.AdvanceAmount; alerts.Add(new("warn", $"{f.FileNo}: advance invoice ({b.Tariff.AdvancePct}%) not yet raised")); }
            if (b.CanRaiseFinal)
            {
                ready += Math.Max(0, b.FinalAmount);
                alerts.Add(new("warn", b.FinalIsCreditNote
                    ? $"{f.FileNo}: bagging closed, final billing is a credit note of USD {-b.FinalAmount:N2}"
                    : $"{f.FileNo}: bagging closed, final invoice ready to raise"));
            }
            if (b.CanRaiseStorage) { ready += b.StorageOutstanding; alerts.Add(new("info", $"{f.FileNo}: USD {b.StorageOutstanding:N2} storage accrued and not invoiced")); }
            if (!p.Reconciles) alerts.Add(new("warn", $"{f.FileNo}: stock does not reconcile by {p.ReconDiffMt:N2} MT"));
            if (f.ManifestMt > 0 && f.DischargeDone && Math.Abs(p.ReceivedMt - f.ManifestMt) / f.ManifestMt > b.Tariff.TolerancePct / 100)
                alerts.Add(new("info", $"{f.FileNo}: received {p.ReceivedMt:N0} MT vs manifest {f.ManifestMt:N0} MT ({(p.ReceivedMt - f.ManifestMt) / f.ManifestMt * 100:N2}%)"));
            readyByFile[f.FileNo] = Money.R2(ready);
        }

        var latest = await db.Tickets.AsNoTracking().Include(t => t.BagSize).OrderByDescending(x => x.WeighedAt).Take(5).ToListAsync(ct);
        var byNo = files.ToDictionary(f => f.FileNo);

        return new DashboardDto(
            clock.Today,
            files.Sum(f => f.DischargedMt), files.Sum(f => f.ManifestMt),
            pos.Values.Sum(p => p.BulkOnHandMt), pos.Values.Sum(p => p.BagsOnHand), pos.Values.Sum(p => p.BaggedOnHandMt),
            readyByFile.Values.Sum(),
            files.Select(f =>
            {
                var p = pos[f.FileNo];
                // Fully received: discharge marked complete, or everything manifested has come over the weighbridge.
                var full = f.DischargeDone || (f.ManifestMt > 0 && p.ReceivedMt >= f.ManifestMt);
                return new FileProgressDto(f.FileNo, f.Vessel!.Name, f.Client!.Name, f.Product!.Name, f.ManifestMt, p.ReceivedMt, p.DispatchedMt, p.BaggedOnHandMt, p.BulkOnHandMt,
                    f.DischargedMt, p.BagsOnHand, readyByFile[f.FileNo], full);
            }).ToList(),
            alerts,
            latest.Select(x => x.ToDto(byNo.GetValueOrDefault(x.FileNo))).ToList());
    }
}

public class PortalService(AppDbContext db, StockService stock)
{
    public async Task<List<OptionDto>> ClientsAsync(CancellationToken ct = default) =>
        await db.Clients.AsNoTracking().Where(c => db.Files.Any(f => f.ClientId == c.Id))
            .OrderBy(c => c.Name).Select(c => new OptionDto(c.Id, c.Name)).ToListAsync(ct);

    public async Task<PortalDto> GetAsync(int clientId, CancellationToken ct = default)
    {
        var client = await db.Clients.AsNoTracking().SingleOrDefaultAsync(c => c.Id == clientId, ct) ?? throw DomainException.NotFound("Client");
        var files = await db.Files.AsNoTracking().WithDetails().Where(f => f.ClientId == clientId).OrderBy(f => f.FileNo).ToListAsync(ct);
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var inv = (await db.Invoices.AsNoTracking().Include(i => i.Client).Where(i => nos.Contains(i.FileNo)).OrderBy(i => i.IssuedOn).ToListAsync(ct)).ToLookup(i => i.FileNo);
        var docs = (await db.Documents.AsNoTracking().Include(d => d.DocumentType).Where(d => nos.Contains(d.FileNo)).OrderByDescending(d => d.UploadedAt).ToListAsync(ct)).ToLookup(d => d.FileNo);

        return new PortalDto(client.Id, client.Name, files.Select(f =>
        {
            var p = pos[f.FileNo];
            // One plain status for the client, in the order the cargo moves.
            var status = p.ReceivedMt <= 0 ? "Awaiting vessel"
                : !f.BaggingClosed && p.BagsMade == 0 ? "Discharging"
                : !f.BaggingClosed ? "Bagging in progress"
                : TariffStatusService.FullyDispatched(true, p) ? "Completed"
                : p.DispatchedMt > 0 ? "Dispatching"
                : "Bagging closed";
            // The journey follows the status, so the stepper and the badge always agree
            // (dispatch can start before bagging closes; that shows in the figures, not as a jump in steps).
            string[] labels = ["Vessel arrived", "Discharging", "Received", "Bagging", "Bagging closed", "Dispatching"];
            var at = status switch
            {
                "Awaiting vessel" => 0, "Discharging" => 1, "Bagging in progress" => 3,
                "Bagging closed" => 4, "Dispatching" => 5, _ => labels.Length
            };
            return new PortalFileDto(f.FileNo, f.Product!.Name, f.Vessel!.Name, f.Voyage, f.Destination, f.BillsOfLading.Select(b => b.BlNo).ToList(), status,
                labels.Select((l, i) => new MilestoneDto(l, i < at ? "done" : i == at ? "current" : "todo")).ToList(),
                f.ManifestMt, p.ReceivedMt, p.BagsOnHand, p.BaggedOnHandMt,
                p.Bags.Where(b => b.OnHand > 0).Select(b => new BagLineDto(b.BagSizeId, b.BagSize, b.Kg, b.Made, b.Lost, b.Dispatched, b.OnHand, b.OnHandMt)).ToList(),
                p.BulkOnHandMt, p.DispatchedMt, p.StorageAccrued,
                inv[f.FileNo].Select(i => i.ToDto()).ToList(), docs[f.FileNo].Select(d => d.ToDto()).ToList());
        }).ToList());
    }
}
