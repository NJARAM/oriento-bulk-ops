using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>
/// What a client sees: only their own cargo, stock, invoices and documents.
/// Client users are pinned to the client on their account; staff may view any client.
/// </summary>
[Route("api/portal")]
[Authorize(Policy = Permissions.ViewPortal)]
public class PortalController(PortalService portal, AppDbContext db) : ApiControllerBase
{
    [HttpGet("clients")]
    public async Task<List<OptionDto>> Clients(CancellationToken ct)
    {
        var all = await portal.ClientsAsync(ct);
        return User.Can(Permissions.Staff) ? all : all.Where(c => c.Id == User.ClientIdOf()).ToList();
    }

    [HttpGet]
    public Task<PortalDto> Get([FromQuery] int? clientId, CancellationToken ct)
    {
        if (!User.Can(Permissions.Staff))
            clientId = User.ClientIdOf() ?? throw Forbidden("Your account is not linked to a client.");
        else if (clientId is null)
            throw new DomainException("Choose a client.");
        return portal.GetAsync(clientId.Value, ct);
    }

    /// <summary>One invoice laid out for preview, printing or saving as PDF. Client users only get their own client's invoices.</summary>
    [HttpGet("invoices/{invoiceNo}")]
    public async Task<InvoiceDocumentDto> Invoice(string invoiceNo, CancellationToken ct)
    {
        var inv = await db.Invoices.AsNoTracking().Include(i => i.Client).SingleOrDefaultAsync(i => i.InvoiceNo == invoiceNo, ct);
        // A client user asking for another client's invoice gets the same answer as for one that does not exist.
        if (inv is null || (!User.Can(Permissions.Staff) && inv.ClientId != User.ClientIdOf()))
            throw DomainException.NotFound($"Invoice {invoiceNo}");
        var f = await db.Files.AsNoTracking().WithDetails().SingleAsync(x => x.FileNo == inv.FileNo, ct);
        var approval = await db.InvoiceRequests.AsNoTracking()
            .Where(r => r.InvoiceNo == invoiceNo && r.Status == ApprovalStatus.Approved).FirstOrDefaultAsync(ct);
        var c = inv.Client!;
        return new InvoiceDocumentDto(inv.ToDto(),
            c.Name, c.Code, c.ContactPerson, c.Phone, c.Email, c.Address, c.TaxNumber,
            f.FileNo, f.Vessel!.Name, f.Voyage, f.Eta, f.Product!.Name, f.Destination, f.BillsOfLading.OrderBy(b => b.BlNo).Select(b => b.BlNo).ToList(),
            approval?.RequestedBy, approval?.DecidedBy, approval?.DecidedAt);
    }
}
