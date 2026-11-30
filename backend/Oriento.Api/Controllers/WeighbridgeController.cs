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
public class WeighbridgeController(AppDbContext db, WeighbridgeService weighbridge, TariffService tariffs, IClock clock, IConfiguration config) : ApiControllerBase
{
    [HttpGet("summary")]
    public async Task<TicketSummaryDto> Summary(CancellationToken ct)
    {
        var t = await tariffs.GetAsync(ct);
        var startOfDay = new DateTimeOffset(clock.Today.ToDateTime(TimeOnly.MinValue), clock.Now.Offset);
        return new TicketSummaryDto(
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.In, ct),
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Pending && x.Direction == TicketDirection.Out, ct),
            await db.Tickets.CountAsync(x => x.Status == TicketStatus.Confirmed && x.ConfirmedAt >= startOfDay, ct),
            await db.Tickets.MaxAsync(x => (DateTimeOffset?)x.WeighedAt, ct),
            t.TolerancePct);
    }

    [HttpGet("tickets")]
    public async Task<List<TicketDto>> List([FromQuery] TicketDirection? direction, [FromQuery] TicketStatus? status, CancellationToken ct)
    {
        var t = await tariffs.GetAsync(ct);
        var q = db.Tickets.AsNoTracking();
        if (direction is not null) q = q.Where(x => x.Direction == direction);
        if (status is not null) q = q.Where(x => x.Status == status);
        var tickets = await q.OrderByDescending(x => x.WeighedAt).Take(500).ToListAsync(ct);
        var fileNos = tickets.Select(x => x.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).Where(f => fileNos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, ct);
        return tickets.Select(x => x.ToDto(files.GetValueOrDefault(x.FileNo), t)).ToList();
    }

    /// <summary>
    /// Ingest endpoint for the weighbridge system. Requires the <c>X-Api-Key</c> header.
    /// Duplicate ticket numbers or API references are rejected with 409.
    /// </summary>
    [HttpPost("tickets")]
    [AllowAnonymous]
    [WeighbridgeApiKey]
    public async Task<ActionResult<TicketDto>> Ingest(TicketIngestRequest request, CancellationToken ct)
    {
        var ticket = await weighbridge.IngestAsync(request, ct);
        return await ToDtoAsync(ticket, ct);
    }

    /// <summary>Demo stand-in for the weighbridge feed (disabled when Weighbridge:EnableSimulator is false).</summary>
    [HttpPost("simulate")]
    [Authorize(Policy = Permissions.SimulateTickets)]
    public async Task<ActionResult<TicketDto>> Simulate([FromQuery] TicketDirection direction, CancellationToken ct)
    {
        if (!config.GetValue("Weighbridge:EnableSimulator", true)) return NotFound();
        return await ToDtoAsync(await weighbridge.SimulateAsync(direction, ct), ct);
    }

    /// <summary>Inbound tickets need ConfirmInbound (stores); outbound need ConfirmOutbound (dispatch).</summary>
    [HttpPost("confirm")]
    public async Task<ConfirmResult> Confirm(ConfirmTicketsRequest request, CancellationToken ct)
    {
        await EnsureMayActOnAsync(request.TicketNos, "confirm", ct);
        return await weighbridge.ConfirmAsync(request.TicketNos, CurrentUser, ct);
    }

    [HttpPost("tickets/{ticketNo}/reject")]
    public async Task<TicketDto> Reject(string ticketNo, RejectTicketRequest request, CancellationToken ct)
    {
        await EnsureMayActOnAsync([ticketNo], "reject", ct);
        return await ToDtoAsync(await weighbridge.RejectAsync(ticketNo, request.Reason, CurrentUser, ct), ct);
    }

    private async Task EnsureMayActOnAsync(IReadOnlyCollection<string> ticketNos, string verb, CancellationToken ct)
    {
        var dirs = await db.Tickets.AsNoTracking().Where(t => ticketNos.Contains(t.TicketNo)).Select(t => t.Direction).Distinct().ToListAsync(ct);
        if (dirs.Contains(TicketDirection.In) && !User.Can(Permissions.ConfirmInbound))
            throw Forbidden($"Your role cannot {verb} inbound tickets.");
        if (dirs.Contains(TicketDirection.Out) && !User.Can(Permissions.ConfirmOutbound))
            throw Forbidden($"Your role cannot {verb} outbound tickets.");
    }

    [HttpPost("tickets/{ticketNo}/approve-variance")]
    [Authorize(Policy = Permissions.ApproveVariance)]
    public async Task<TicketDto> ApproveVariance(string ticketNo, CancellationToken ct) =>
        await ToDtoAsync(await weighbridge.ApproveVarianceAsync(ticketNo, CurrentUser, ct), ct);

    private async Task<TicketDto> ToDtoAsync(WeighbridgeTicket ticket, CancellationToken ct)
    {
        var file = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).SingleOrDefaultAsync(f => f.FileNo == ticket.FileNo, ct);
        return ticket.ToDto(file, await tariffs.GetAsync(ct));
    }
}
