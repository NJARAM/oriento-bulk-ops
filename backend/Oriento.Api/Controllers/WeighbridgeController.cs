using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

[Route("api/weighbridge")]
[Authorize(Policy = Permissions.Staff)]
public class WeighbridgeController(AppDbContext db, WeighbridgeService weighbridge, TariffStatusService tariffStatus, IClock clock) : ApiControllerBase
{
    private async Task<bool> DemoEnabledAsync(CancellationToken ct) =>
        (await db.Settings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1, ct))?.DemoTicketsEnabled ?? true;

    [HttpGet("summary")]
    public async Task<TicketSummaryDto> Summary(CancellationToken ct)
    {
        var startOfDay = new DateTimeOffset(clock.Today.ToDateTime(TimeOnly.MinValue), clock.Now.Offset);
        return new TicketSummaryDto(
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.In, ct),
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.Out, ct),
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Confirmed && x.ConfirmedAt >= startOfDay, ct),
            await db.Tickets.MaxAsync(x => (DateTimeOffset?)x.WeighedAt, ct),
            await DemoEnabledAsync(ct),
            await db.Tickets.CountAsync(x => x.IsDemo && x.Status == TicketStatus.Pending, ct));
    }

    /// <summary>Tickets, newest first, optionally for one vessel.</summary>
    [HttpGet("tickets")]
    public async Task<List<TicketDto>> List([FromQuery] TicketDirection? direction, [FromQuery] TicketStatus? status, [FromQuery] int? vesselId, CancellationToken ct)
    {
        var q = db.Tickets.AsNoTracking().Include(t => t.BagSize).AsQueryable();
        if (direction is not null) q = q.Where(x => x.Direction == direction);
        if (status is not null) q = q.Where(x => x.Status == status);
        if (vesselId is not null) q = q.Where(x => db.Files.Any(f => f.FileNo == x.FileNo && f.VesselId == vesselId));
        var tickets = await q.OrderByDescending(x => x.WeighedAt).Take(500).ToListAsync(ct);
        var fileNos = tickets.Select(x => x.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().WithDetails().Where(f => fileNos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, ct);
        return tickets.Select(x => x.ToDto(files.GetValueOrDefault(x.FileNo))).ToList();
    }

    /// <summary>
    /// Ingest endpoint for the weighbridge system. Requires the <c>X-Api-Key</c> header.
    /// Outbound tickets carry <c>bags</c> and <c>bagSizeKg</c>. Duplicate ticket numbers or API references get 409.
    /// </summary>
    [HttpPost("tickets")]
    [AllowAnonymous]
    [WeighbridgeApiKey]
    public async Task<ActionResult<TicketDto>> Ingest(TicketIngestRequest request, CancellationToken ct) =>
        await ToDtoAsync(await weighbridge.IngestAsync(request, ct), ct);

    /// <summary>Creates a dummy ticket for demos and training. It is flagged as a demo ticket everywhere it shows.</summary>
    [HttpPost("simulate")]
    [Authorize(Policy = Permissions.SimulateTickets)]
    public async Task<ActionResult<TicketDto>> Simulate(SimulateTicketRequest request, CancellationToken ct)
    {
        if (!await DemoEnabledAsync(ct)) throw new DomainException("Dummy tickets are switched off. An administrator can switch them on at the top of the Weighbridge page.", StatusCodes.Status403Forbidden);
        return await ToDtoAsync(await weighbridge.SimulateAsync(request, ct), ct);
    }

    /// <summary>Switches dummy tickets on or off for everyone.</summary>
    [HttpPut("demo-settings")]
    [Authorize(Policy = Permissions.ManageSettings)]
    public async Task<IActionResult> DemoSettings(DemoSettingsRequest request, CancellationToken ct)
    {
        var s = await db.Settings.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (s is null) { s = new SystemSettings(); db.Settings.Add(s); }
        s.DemoTicketsEnabled = request.Enabled;
        await db.SaveChangesAsync(ct);
        return Ok(new { s.DemoTicketsEnabled });
    }

    /// <summary>Deletes dummy tickets that are still pending (confirmed ones stay: they have moved stock).</summary>
    [HttpDelete("demo-tickets")]
    [Authorize(Policy = Permissions.SimulateTickets)]
    public async Task<IActionResult> DeleteDemoTickets(CancellationToken ct) =>
        Ok(new { deleted = await weighbridge.DeletePendingDemoAsync(ct) });

    /// <summary>Confirms tickets for one vessel. Inbound needs ConfirmInbound (stores); outbound needs ConfirmOutbound (dispatch).</summary>
    [HttpPost("confirm")]
    public async Task<ConfirmResult> Confirm(ConfirmTicketsRequest request, CancellationToken ct)
    {
        await EnsureMayActOnAsync(request.TicketNos, "confirm", ct);
        var result = await weighbridge.ConfirmAsync(request.TicketNos, request.VesselId, CurrentUser, ct);
        // A dispatch that empties a closed file makes its tariff inactive.
        var fileNos = await db.Tickets.AsNoTracking().Where(t => request.TicketNos.Contains(t.TicketNo)).Select(t => t.FileNo).Distinct().ToListAsync(ct);
        await tariffStatus.RefreshAsync(fileNos, ct);
        return result;
    }

    [HttpPost("tickets/{ticketNo}/reject")]
    public async Task<TicketDto> Reject(string ticketNo, RejectTicketRequest request, CancellationToken ct)
    {
        await EnsureMayActOnAsync([ticketNo], "reject", ct);
        return await ToDtoAsync(await weighbridge.RejectAsync(ticketNo, request.Reason, CurrentUser, ct), ct);
    }

    /// <summary>
    /// Weight variance report: outbound tickets (pending and confirmed, not rejected) weighed between <c>from</c> and
    /// <c>to</c> (terminal dates, inclusive; default the last 30 days), with expected vs net weight against each file's tolerance.
    /// </summary>
    [HttpGet("variance")]
    public async Task<List<TicketDto>> Variance([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var end = to ?? clock.Today;
        var start = from ?? end.AddDays(-29);
        if (start > end) throw new DomainException("The start date is after the end date.");
        var offset = clock.Now.Offset;
        var lo = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), offset);
        var hi = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue), offset);
        var tickets = await db.Tickets.AsNoTracking().Include(t => t.BagSize)
            .Where(t => t.Direction == TicketDirection.Out && t.Status != TicketStatus.Rejected && t.WeighedAt >= lo && t.WeighedAt < hi)
            .OrderByDescending(t => t.WeighedAt).ToListAsync(ct);
        var fileNos = tickets.Select(x => x.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().WithDetails().Where(f => fileNos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, ct);
        return tickets.Select(x => x.ToDto(files.GetValueOrDefault(x.FileNo))).ToList();
    }

    private async Task EnsureMayActOnAsync(IReadOnlyCollection<string> ticketNos, string verb, CancellationToken ct)
    {
        var dirs = await db.Tickets.AsNoTracking().Where(t => ticketNos.Contains(t.TicketNo)).Select(t => t.Direction).Distinct().ToListAsync(ct);
        if (dirs.Contains(TicketDirection.In) && !User.Can(Permissions.ConfirmInbound))
            throw Forbidden($"Your role cannot {verb} inbound tickets.");
        if (dirs.Contains(TicketDirection.Out) && !User.Can(Permissions.ConfirmOutbound))
            throw Forbidden($"Your role cannot {verb} outbound tickets.");
    }

    private async Task<TicketDto> ToDtoAsync(WeighbridgeTicket ticket, CancellationToken ct)
    {
        if (ticket.BagSizeId is int id && ticket.BagSize is null)
            ticket.BagSize = await db.BagSizes.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct);
        var file = await db.Files.AsNoTracking().WithDetails().SingleOrDefaultAsync(f => f.FileNo == ticket.FileNo, ct);
        return ticket.ToDto(file);
    }
}
