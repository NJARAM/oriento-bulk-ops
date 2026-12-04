using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>
/// Tickets arrive from the weighbridge system; stock only moves when a clerk confirms them for a vessel.
/// Outbound tickets are checked against bags in stock (per bag size) and the file's weight tolerance.
/// </summary>
public class WeighbridgeService(AppDbContext db, IClock clock, NumberService numbers, StockService stock, TariffService tariffs)
{
    private const int TruckPayloadKg = 30_000;

    /// <summary>Needs <c>BagSize</c> loaded on the ticket.</summary>
    public static decimal ExpectedMt(WeighbridgeTicket t) => (t.Bags ?? 0) * (t.BagSize?.Mt ?? 0);

    public static decimal VariancePct(WeighbridgeTicket t)
    {
        if (t.Direction != TicketDirection.Out) return 0;
        var exp = ExpectedMt(t);
        return exp == 0 ? 0 : Math.Round((t.NetMt - exp) / exp * 100, 2);
    }

    public static bool NeedsVarianceApproval(WeighbridgeTicket t, decimal tolerancePct) =>
        t.Direction == TicketDirection.Out && Math.Abs(VariancePct(t)) > tolerancePct && !t.VarianceApproved;

    public async Task<WeighbridgeTicket> IngestAsync(TicketIngestRequest r, CancellationToken ct = default) => await IngestAsync(r, false, ct);

    private async Task<WeighbridgeTicket> IngestAsync(TicketIngestRequest r, bool isDemo, CancellationToken ct)
    {
        if (await db.Tickets.AnyAsync(t => t.TicketNo == r.TicketNo || t.ApiRef == r.ApiRef, ct))
            throw DomainException.Conflict($"Ticket {r.TicketNo} ({r.ApiRef}) was already received.", "duplicate");
        if (r.GrossKg <= r.TareKg) throw new DomainException("Gross weight must be above tare.");
        if (!await db.Files.AnyAsync(f => f.FileNo == r.FileNo, ct)) throw new DomainException($"Unknown file number {r.FileNo}.");

        var dir = r.Direction.Equals("OUTBOUND", StringComparison.OrdinalIgnoreCase) || r.Direction.Equals("OUT", StringComparison.OrdinalIgnoreCase)
            ? TicketDirection.Out : TicketDirection.In;
        BagSize? size = null;
        if (dir == TicketDirection.Out)
        {
            if (r.Bags is not > 0) throw new DomainException("Outbound tickets must state the number of bags.");
            if (r.BagSizeKg is not > 0) throw new DomainException("Outbound tickets must state the bag size in kg (bagSizeKg).");
            size = await db.BagSizes.SingleOrDefaultAsync(b => b.Kg == r.BagSizeKg, ct)
                   ?? throw new DomainException($"No bag size of {r.BagSizeKg} kg is set up. Add it under Master data.");
        }

        var t = new WeighbridgeTicket
        {
            TicketNo = r.TicketNo, ApiRef = r.ApiRef, Direction = dir, Truck = r.Vehicle, Driver = r.Driver, FileNo = r.FileNo,
            Bags = dir == TicketDirection.Out ? r.Bags : null, BagSizeId = size?.Id, BagSize = size,
            GrossT = r.GrossKg / 1000m, TareT = r.TareKg / 1000m, WeighedAt = r.WeighedAt ?? clock.Now, IsDemo = isDemo
        };
        db.Tickets.Add(t);
        await db.SaveChangesAsync(ct);
        return t;
    }

    /// <summary>
    /// Sample ticket for training and demos, posted through the same ingest path as the real feed.
    /// Inbound: a truck of bulk for the file. Outbound: one truckload (about 30 t) of the chosen bag size.
    /// </summary>
    public async Task<WeighbridgeTicket> SimulateAsync(SimulateTicketRequest req, CancellationToken ct = default)
    {
        var rnd = Random.Shared;
        var api = $"API-{await numbers.NextAsync(Sequences.ApiRef, ct):X}";
        var plate = $"T {rnd.Next(100, 999)} {(req.Direction == TicketDirection.In ? 'D' : 'E')}{"ABCDEFGHJKLM"[rnd.Next(12)]}{"XQ"[rnd.Next(2)]}";
        var driver = new[] { "B. Komba", "F. Mwita", "G. Temba", "L. Shayo", "N. Mbwana" }[rnd.Next(5)];
        var tare = 14.6m + (decimal)rnd.NextDouble() * 0.9m;

        if (req.Direction == TicketDirection.In)
        {
            var q = db.Files.AsNoTracking();
            var file = !string.IsNullOrWhiteSpace(req.FileNo)
                ? await q.SingleOrDefaultAsync(f => f.FileNo == req.FileNo, ct) ?? throw DomainException.NotFound($"File {req.FileNo}")
                : await q.Where(f => !f.DischargeDone && f.ManifestMt > 0 && f.Eta <= clock.Today).OrderBy(f => f.Eta).FirstOrDefaultAsync(ct)
                  ?? throw new DomainException("No vessel is discharging. Choose a file to simulate a ticket for.");
            if (file.BaggingClosed) throw new DomainException($"Bagging is closed on {file.FileNo}; it takes no more inbound trucks.");
            var gross = tare + 28m + (decimal)rnd.NextDouble() * 2m;
            return await IngestAsync(new TicketIngestRequest($"WB-IN-{await numbers.NextAsync(Sequences.TicketIn, ct)}", api, "INBOUND",
                plate, driver, file.FileNo, null, null, (int)(gross * 1000), (int)(tare * 1000), clock.Now), true, ct);
        }

        // Outbound: a file and bag size with at least one truckload in stock.
        var sizes = await tariffs.BagSizesAsync(ct);
        var candidates = string.IsNullOrWhiteSpace(req.FileNo)
            ? await db.Files.AsNoTracking().Select(f => f.FileNo).ToListAsync(ct)
            : [req.FileNo!];
        var positions = await stock.GetPositionsAsync(candidates, ct);
        var pick = positions.Values
            .SelectMany(p => p.Bags.Select(b => (p.FileNo, Line: b)))
            .Where(x => req.BagSizeId is null || x.Line.BagSizeId == req.BagSizeId)
            .Select(x => (x.FileNo, x.Line, PerTruck: Math.Max(1, TruckPayloadKg / Math.Max(1, x.Line.Kg))))
            .Where(x => x.Line.OnHand >= x.PerTruck)
            .OrderByDescending(x => x.Line.OnHand)
            .FirstOrDefault();
        if (pick.FileNo is null)
            throw new DomainException(req.BagSizeId is null ? "No file has a truckload of bags in stock." : "Not enough bags of that size in stock for a truckload.");

        var size = sizes[pick.Line.BagSizeId];
        var bags = pick.PerTruck;
        var offset = rnd.NextDouble() < 0.25 ? (rnd.NextDouble() < 0.5 ? -0.35m : 0.4m) : ((decimal)rnd.NextDouble() - 0.5m) * 0.08m;
        var grossOut = tare + bags * size.Mt + offset;
        return await IngestAsync(new TicketIngestRequest($"WB-OUT-{await numbers.NextAsync(Sequences.TicketOut, ct):00000}", api, "OUTBOUND",
            plate, driver, pick.FileNo, bags, size.Kg, (int)(grossOut * 1000), (int)(tare * 1000), clock.Now), true, ct);
    }

    public async Task<ConfirmResult> ConfirmAsync(IReadOnlyCollection<string> ticketNos, int vesselId, string user, CancellationToken ct = default)
    {
        if (ticketNos.Count == 0) throw new DomainException("Select at least one ticket.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var nos = ticketNos.Distinct().ToArray();
        var tickets = await db.Tickets.FromSqlInterpolated($"SELECT * FROM \"Tickets\" WHERE \"TicketNo\" = ANY({nos}) FOR UPDATE").ToListAsync(ct);
        var missing = nos.Except(tickets.Select(t => t.TicketNo)).ToList();
        if (missing.Count > 0) throw DomainException.NotFound($"Ticket {string.Join(", ", missing)}");
        var notPending = tickets.Where(t => t.Status != TicketStatus.Pending).Select(t => t.TicketNo).ToList();
        if (notPending.Count > 0) throw DomainException.Conflict($"Already processed: {string.Join(", ", notPending)}.");

        var fileNos = tickets.Select(t => t.FileNo).Distinct().ToArray();
        var files = await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = ANY({fileNos}) FOR UPDATE").ToDictionaryAsync(f => f.FileNo, ct);
        var vessel = await db.Vessels.AsNoTracking().SingleOrDefaultAsync(v => v.Id == vesselId, ct) ?? throw DomainException.NotFound("Vessel");
        var wrongVessel = tickets.Where(t => files[t.FileNo].VesselId != vesselId).Select(t => t.TicketNo).ToList();
        if (wrongVessel.Count > 0)
            throw new DomainException($"Not on {vessel.Name}: {string.Join(", ", wrongVessel)}. Confirm each vessel's tickets separately.");

        var sizes = await tariffs.BagSizesAsync(ct);
        var fileTariffs = await tariffs.ForFilesAsync(fileNos, ct);
        var breaches = tickets.Where(t =>
        {
            if (t.Direction != TicketDirection.Out || t.VarianceApproved) return false;
            var exp = (t.Bags ?? 0) * (t.BagSizeId is int id && sizes.TryGetValue(id, out var s) ? s.Mt : 0);
            return exp > 0 && Math.Abs((t.NetMt - exp) / exp * 100) > fileTariffs[t.FileNo].TolerancePct;
        }).Select(t => t.TicketNo).ToList();
        if (breaches.Count > 0) throw new DomainException($"Supervisor must approve the weight variance on {string.Join(", ", breaches)} first.");

        var outs = tickets.Where(t => t.Direction == TicketDirection.Out).ToList();
        if (outs.Count > 0)
        {
            var positions = await stock.GetPositionsAsync(outs.Select(t => t.FileNo).Distinct().ToList(), ct);
            foreach (var g in outs.GroupBy(t => (t.FileNo, t.BagSizeId)))
            {
                var need = g.Sum(t => t.Bags ?? 0);
                var have = g.Key.BagSizeId is int sid ? positions[g.Key.FileNo].BagsOnHandOf(sid) : 0;
                var sizeName = g.Key.BagSizeId is int s2 ? sizes.GetValueOrDefault(s2)?.Name : "unknown size";
                if (need > have) throw new DomainException($"{g.Key.FileNo}: only {have:N0} bags of {sizeName} in stock, {need:N0} selected.");
            }
        }

        var today = clock.Today;
        foreach (var t in tickets)
        {
            var f = files[t.FileNo];
            if (t.Direction == TicketDirection.In)
            {
                db.StockMovements.Add(new StockMovement
                {
                    FileNo = t.FileNo, OccurredOn = today, Kind = MovementKind.Receipt, Reference = t.TicketNo,
                    ReceivedMt = t.NetMt, RecordedBy = user
                });
                f.FirstReceiptOn ??= today;
            }
            else
            {
                db.StockMovements.Add(new StockMovement
                {
                    FileNo = t.FileNo, OccurredOn = today, Kind = MovementKind.Dispatch, Reference = t.TicketNo,
                    BagSizeId = t.BagSizeId, BagsOut = t.Bags ?? 0, RecordedBy = user
                });
            }
            t.Status = TicketStatus.Confirmed;
            t.ConfirmedBy = user;
            t.ConfirmedAt = clock.Now;
        }
        await db.SaveChangesAsync(ct);

        // Discharged can never trail what has been received.
        var receivedNow = await stock.GetPositionsAsync(tickets.Where(t => t.Direction == TicketDirection.In).Select(t => t.FileNo).Distinct().ToList(), ct);
        foreach (var (no, p) in receivedNow) files[no].DischargedMt = Math.Max(files[no].DischargedMt, p.ReceivedMt);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ConfirmResult(tickets.Count,
            tickets.Where(t => t.Direction == TicketDirection.In).Sum(t => t.NetMt),
            outs.Sum(t => t.Bags ?? 0));
    }

    /// <summary>Removes dummy tickets that are still pending. Confirmed ones stay, because they have moved stock.</summary>
    public async Task<int> DeletePendingDemoAsync(CancellationToken ct = default) =>
        await db.Tickets.Where(t => t.IsDemo && t.Status == TicketStatus.Pending).ExecuteDeleteAsync(ct);

    public async Task<WeighbridgeTicket> RejectAsync(string ticketNo, string reason, string user, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Enter a reason for rejecting the ticket.");
        var t = await PendingAsync(ticketNo, ct);
        t.Status = TicketStatus.Rejected;
        t.RejectReason = reason.Trim();
        t.ConfirmedBy = user;
        t.ConfirmedAt = clock.Now;
        await db.SaveChangesAsync(ct);
        return t;
    }

    public async Task<WeighbridgeTicket> ApproveVarianceAsync(string ticketNo, string supervisor, CancellationToken ct = default)
    {
        var t = await PendingAsync(ticketNo, ct);
        if (t.Direction != TicketDirection.Out) throw new DomainException("Only outbound tickets carry a weight variance.");
        t.VarianceApproved = true;
        t.VarianceApprovedBy = supervisor;
        await db.SaveChangesAsync(ct);
        return t;
    }

    private async Task<WeighbridgeTicket> PendingAsync(string ticketNo, CancellationToken ct)
    {
        var t = await db.Tickets.Include(x => x.BagSize).SingleOrDefaultAsync(x => x.TicketNo == ticketNo, ct) ?? throw DomainException.NotFound($"Ticket {ticketNo}");
        if (t.Status != TicketStatus.Pending) throw DomainException.Conflict($"Ticket {ticketNo} is already {t.Status.ToString().ToLowerInvariant()}.");
        return t;
    }
}
