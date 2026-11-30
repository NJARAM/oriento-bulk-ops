using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>
/// Tickets arrive from the weighbridge system; stock only moves when a clerk confirms them.
/// Outbound tickets are checked against bag stock, the release order balance and the weight tolerance.
/// </summary>
public class WeighbridgeService(AppDbContext db, IClock clock, NumberService numbers, StockService stock, TariffService tariffs)
{
    public static decimal ExpectedMt(WeighbridgeTicket t, Tariff tariff) => (t.Bags ?? 0) * tariff.BagMt;

    public static decimal VariancePct(WeighbridgeTicket t, Tariff tariff)
    {
        if (t.Direction != TicketDirection.Out) return 0;
        var exp = ExpectedMt(t, tariff);
        return exp == 0 ? 0 : Math.Round((t.NetMt - exp) / exp * 100, 2);
    }

    public static bool NeedsVarianceApproval(WeighbridgeTicket t, Tariff tariff) =>
        t.Direction == TicketDirection.Out && Math.Abs(VariancePct(t, tariff)) > tariff.TolerancePct && !t.VarianceApproved;

    public async Task<WeighbridgeTicket> IngestAsync(TicketIngestRequest r, CancellationToken ct = default)
    {
        if (await db.Tickets.AnyAsync(t => t.TicketNo == r.TicketNo || t.ApiRef == r.ApiRef, ct))
            throw DomainException.Conflict($"Ticket {r.TicketNo} ({r.ApiRef}) was already received.", "duplicate");
        if (r.GrossKg <= r.TareKg) throw new DomainException("Gross weight must be above tare.");
        if (!await db.Files.AnyAsync(f => f.FileNo == r.FileNo, ct)) throw new DomainException($"Unknown file number {r.FileNo}.");

        var dir = r.Direction.Equals("OUTBOUND", StringComparison.OrdinalIgnoreCase) || r.Direction.Equals("OUT", StringComparison.OrdinalIgnoreCase)
            ? TicketDirection.Out : TicketDirection.In;
        if (dir == TicketDirection.Out)
        {
            if (r.Bags is not > 0) throw new DomainException("Outbound tickets must state the number of bags.");
            var ro = await db.ReleaseOrders.AsNoTracking().SingleOrDefaultAsync(x => x.ReleaseOrderNo == r.ReleaseOrder, ct);
            if (ro is null || ro.FileNo != r.FileNo) throw new DomainException($"Release order {r.ReleaseOrder} is not on file {r.FileNo}.");
        }

        var t = new WeighbridgeTicket
        {
            TicketNo = r.TicketNo, ApiRef = r.ApiRef, Direction = dir, Truck = r.Vehicle, Driver = r.Driver, FileNo = r.FileNo,
            ReleaseOrderNo = dir == TicketDirection.Out ? r.ReleaseOrder : null, Bags = dir == TicketDirection.Out ? r.Bags : null,
            GrossT = r.GrossKg / 1000m, TareT = r.TareKg / 1000m, WeighedAt = r.WeighedAt ?? clock.Now
        };
        db.Tickets.Add(t);
        await db.SaveChangesAsync(ct);
        return t;
    }

    /// <summary>Stand-in for the weighbridge system during demos: posts a plausible ticket through the same ingest path.</summary>
    public async Task<WeighbridgeTicket> SimulateAsync(TicketDirection dir, CancellationToken ct = default)
    {
        var rnd = Random.Shared;
        var tariff = await tariffs.GetAsync(ct);
        var api = $"API-{await numbers.NextAsync(Sequences.ApiRef, ct):X}";
        var plate = $"T {rnd.Next(100, 999)} {(dir == TicketDirection.In ? 'D' : 'E')}{"ABCDEFGHJKLM"[rnd.Next(12)]}{"XQ"[rnd.Next(2)]}";
        var driver = new[] { "B. Komba", "F. Mwita", "G. Temba", "L. Shayo", "N. Mbwana" }[rnd.Next(5)];
        var tare = 14.6m + (decimal)rnd.NextDouble() * 0.9m;

        if (dir == TicketDirection.In)
        {
            var file = await db.Files.AsNoTracking().Where(f => !f.DischargeDone && f.ManifestMt > 0 && f.Eta <= clock.Today)
                           .OrderBy(f => f.Eta).FirstOrDefaultAsync(ct)
                       ?? throw new DomainException("No vessel is discharging, so there is nothing to weigh in.");
            var gross = tare + 28m + (decimal)rnd.NextDouble() * 2m;
            return await IngestAsync(new TicketIngestRequest($"WB-IN-{await numbers.NextAsync(Sequences.TicketIn, ct)}", api, "INBOUND",
                plate, driver, file.FileNo, null, null, (int)(gross * 1000), (int)(tare * 1000), clock.Now), ct);
        }

        // Outbound: pick a release order that still has at least one truckload left.
        var ros = await db.ReleaseOrders.AsNoTracking().OrderByDescending(r => r.IssuedOn).ToListAsync(ct);
        var released = await stock.ReleasedBagsAsync(ros.Select(r => r.ReleaseOrderNo).ToList(), ct);
        var positions = await stock.GetPositionsAsync(ros.Select(r => r.FileNo).Distinct().ToList(), ct);
        var pick = ros.FirstOrDefault(r => r.AuthorisedBags - released.GetValueOrDefault(r.ReleaseOrderNo) >= 600
                                           && positions.TryGetValue(r.FileNo, out var p) && p.BagsOnHand >= 600)
                   ?? throw new DomainException("No release order has bags left to dispatch.");
        const int bags = 600;
        var offset = rnd.NextDouble() < 0.25 ? (rnd.NextDouble() < 0.5 ? -0.35m : 0.4m) : ((decimal)rnd.NextDouble() - 0.5m) * 0.08m;
        var grossOut = tare + bags * tariff.BagMt + offset;
        return await IngestAsync(new TicketIngestRequest($"WB-OUT-{await numbers.NextAsync(Sequences.TicketOut, ct):00000}", api, "OUTBOUND",
            plate, driver, pick.FileNo, pick.ReleaseOrderNo, bags, (int)(grossOut * 1000), (int)(tare * 1000), clock.Now), ct);
    }

    public async Task<ConfirmResult> ConfirmAsync(IReadOnlyCollection<string> ticketNos, string user, CancellationToken ct = default)
    {
        if (ticketNos.Count == 0) throw new DomainException("Select at least one ticket.");
        var tariff = await tariffs.GetAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var nos = ticketNos.Distinct().ToArray();
        var tickets = await db.Tickets.FromSqlInterpolated($"SELECT * FROM \"Tickets\" WHERE \"TicketNo\" = ANY({nos}) FOR UPDATE").ToListAsync(ct);
        var missing = nos.Except(tickets.Select(t => t.TicketNo)).ToList();
        if (missing.Count > 0) throw DomainException.NotFound($"Ticket {string.Join(", ", missing)}");
        var notPending = tickets.Where(t => t.Status != TicketStatus.Pending).Select(t => t.TicketNo).ToList();
        if (notPending.Count > 0) throw DomainException.Conflict($"Already processed: {string.Join(", ", notPending)}.");
        var breaches = tickets.Where(t => NeedsVarianceApproval(t, tariff)).Select(t => t.TicketNo).ToList();
        if (breaches.Count > 0) throw new DomainException($"Supervisor must approve the weight variance on {string.Join(", ", breaches)} first.");

        var fileNos = tickets.Select(t => t.FileNo).Distinct().ToArray();
        var files = await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = ANY({fileNos}) FOR UPDATE").ToDictionaryAsync(f => f.FileNo, ct);

        var outs = tickets.Where(t => t.Direction == TicketDirection.Out).ToList();
        if (outs.Count > 0)
        {
            var positions = await stock.GetPositionsAsync(outs.Select(t => t.FileNo).Distinct().ToList(), ct);
            foreach (var g in outs.GroupBy(t => t.FileNo))
            {
                var need = g.Sum(t => t.Bags ?? 0);
                var have = positions[g.Key].BagsOnHand;
                if (need > have) throw new DomainException($"{g.Key}: only {have:N0} bags in stock, {need:N0} selected.");
            }
            var roNos = outs.Select(t => t.ReleaseOrderNo!).Distinct().ToList();
            var ros = await db.ReleaseOrders.AsNoTracking().Where(r => roNos.Contains(r.ReleaseOrderNo)).ToDictionaryAsync(r => r.ReleaseOrderNo, ct);
            var released = await stock.ReleasedBagsAsync(roNos, ct);
            foreach (var g in outs.GroupBy(t => t.ReleaseOrderNo!))
            {
                var left = ros[g.Key].AuthorisedBags - released.GetValueOrDefault(g.Key);
                var need = g.Sum(t => t.Bags ?? 0);
                if (need > left) throw new DomainException($"Release order {g.Key} has {left:N0} bags left, {need:N0} selected.");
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
                    ReleaseOrderNo = t.ReleaseOrderNo, BagsOut = t.Bags ?? 0, RecordedBy = user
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
        var t = await db.Tickets.SingleOrDefaultAsync(x => x.TicketNo == ticketNo, ct) ?? throw DomainException.NotFound($"Ticket {ticketNo}");
        if (t.Status != TicketStatus.Pending) throw DomainException.Conflict($"Ticket {ticketNo} is already {t.Status.ToString().ToLowerInvariant()}.");
        return t;
    }
}
