using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Oriento.Api.Common;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>
/// What a client sees: only their own cargo, stock, invoices and documents.
/// Client users are pinned to the client on their account; staff may view any client.
/// </summary>
[Route("api/portal")]
[Authorize(Policy = Permissions.ViewPortal)]
public class PortalController(PortalService portal) : ApiControllerBase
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
}
