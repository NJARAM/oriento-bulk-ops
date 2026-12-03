using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Gross profit per vessel and the direct costs posted against it by category.</summary>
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
        return new PnlOverviewDto(r, c, r - c, r == 0 ? 0 : Math.Round((r - c) / r * 100, 2), all);
    }

    [HttpPost("costs")]
    [Authorize(Policy = Permissions.ManageCosts)]
    public async Task<VesselCostDto> AddCost(CreateVesselCostRequest request, CancellationToken ct)
    {
        var vessel = await db.Vessels.AsNoTracking().SingleOrDefaultAsync(v => v.Id == request.VesselId, ct) ?? throw DomainException.NotFound("Vessel");
        var cat = await db.CostCategories.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.CostCategoryId, ct) ?? throw DomainException.NotFound("Cost category");
        if (!cat.IsActive) throw new DomainException($"Cost category {cat.Name} is no longer in use.");
        var c = new VesselCost
        {
            VesselId = vessel.Id, CostCategoryId = cat.Id,
            Description = string.IsNullOrWhiteSpace(request.Description) ? "Cost" : request.Description.Trim(),
            Amount = Money.R2(request.Amount), PostedOn = clock.Today
        };
        db.VesselCosts.Add(c);
        await db.SaveChangesAsync(ct);
        return new VesselCostDto(c.Id, vessel.Id, vessel.Name, cat.Id, cat.Name, c.Description, c.Amount, c.PostedOn);
    }

    [HttpDelete("costs/{id:int}")]
    [Authorize(Policy = Permissions.ManageCosts)]
    public async Task<IActionResult> DeleteCost(int id, CancellationToken ct)
    {
        var n = await db.VesselCosts.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        return n == 0 ? NotFound() : NoContent();
    }
}
