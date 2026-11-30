using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Gross profit per vessel call and the direct costs posted against it.</summary>
[Route("api/vessel-pnl")]
[Authorize(Policy = Permissions.Staff)]
public class VesselPnlController(AppDbContext db, PnlService pnl, IClock clock) : ApiControllerBase
{
    [HttpGet]
    public async Task<PnlOverviewDto> Overview(CancellationToken ct)
    {
        var all = await pnl.GetAllAsync(ct);
        var r = all.Sum(v => v.TotalRevenue);
        var c = all.Sum(v => v.TotalCost);
        return new PnlOverviewDto(r, c, r - c, r == 0 ? 0 : Math.Round((r - c) / r * 100, 2), all, CostCategories.All);
    }

    /// <summary>One vessel. The name goes in the query string because vessel names contain spaces.</summary>
    [HttpGet("vessel")]
    public Task<VesselPnlDto> Vessel([FromQuery] string name, CancellationToken ct) => pnl.GetAsync(name, ct);

    [HttpPost("costs")]
    [Authorize(Policy = Permissions.ManageCosts)]
    public async Task<VesselCostDto> AddCost(CreateVesselCostRequest request, CancellationToken ct)
    {
        if (!CostCategories.All.Contains(request.Category)) throw new DomainException($"Unknown cost category '{request.Category}'.");
        if (!await db.Files.AnyAsync(f => f.Vessel == request.Vessel, ct)) throw new DomainException($"No file is open for vessel {request.Vessel}.");
        var c = new VesselCost
        {
            Vessel = request.Vessel, Category = request.Category,
            Description = string.IsNullOrWhiteSpace(request.Description) ? "Cost" : request.Description.Trim(),
            Amount = Money.R2(request.Amount), PostedOn = clock.Today
        };
        db.VesselCosts.Add(c);
        await db.SaveChangesAsync(ct);
        return new VesselCostDto(c.Id, c.Vessel, c.Category, c.Description, c.Amount, c.PostedOn);
    }

    [HttpDelete("costs/{id:int}")]
    [Authorize(Policy = Permissions.ManageCosts)]
    public async Task<IActionResult> DeleteCost(int id, CancellationToken ct)
    {
        var n = await db.VesselCosts.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        return n == 0 ? NotFound() : NoContent();
    }
}
