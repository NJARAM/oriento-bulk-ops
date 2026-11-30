using Oriento.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

[Route("api/dashboard")]
[Authorize(Policy = Permissions.Staff)]
public class DashboardController(DashboardService dashboard) : ApiControllerBase
{
    /// <summary>Headline figures, progress per file, alerts and the latest weighbridge tickets.</summary>
    [HttpGet]
    public Task<DashboardDto> Get(CancellationToken ct) => dashboard.GetAsync(ct);
}
