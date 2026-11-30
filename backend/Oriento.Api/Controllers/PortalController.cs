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
    public async Task<string[]> Clients(CancellationToken ct) =>
        User.Can(Permissions.Staff) ? await portal.ClientsAsync(ct) : [User.ClientOf() ?? ""];

    [HttpGet]
    public Task<PortalDto> Get([FromQuery] string? client, CancellationToken ct)
    {
        if (!User.Can(Permissions.Staff))
            client = User.ClientOf() ?? throw Forbidden("Your account is not linked to a client.");
        else if (string.IsNullOrWhiteSpace(client))
            throw new DomainException("Choose a client.");
        return portal.GetAsync(client, ct);
    }
}
