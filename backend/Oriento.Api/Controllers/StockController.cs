using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Receipt, bagging (by bag size), rebagging and dispatch per file, reconciled from the stock ledger.</summary>
[Route("api/stock")]
[Authorize(Policy = Permissions.Staff)]
public class StockController(AppDbContext db, StockService stock, StockOperationsService operations, TariffService tariffs, TariffStatusService tariffStatus) : ApiControllerBase
{
    [HttpGet]
    public async Task<List<StockRowDto>> List(CancellationToken ct)
    {
        var files = await db.Files.AsNoTracking().WithDetails().OrderBy(f => f.FileNo).ToListAsync(ct);
        var nos = files.Select(f => f.FileNo).ToList();
        var pos = await stock.GetPositionsAsync(nos, ct);
        var fileTariffs = await tariffs.ForFilesAsync(nos, ct);
        return files.Select(f =>
        {
            var p = pos[f.FileNo];
            return new StockRowDto(f.FileNo, f.Client!.Name, f.Product!.Name, f.Vessel!.Name, fileTariffs[f.FileNo].DefaultBagSizeId,
                p.ReceivedMt, p.BulkOnHandMt, p.BagsMade, p.BagsOnHand, p.BaggedOnHandMt, p.DispatchedMt, p.LossMt,
                p.TornBags, p.RebaggedBags, p.OnHandMt, f.BaggingClosed, p.Reconciles, p.ReconDiffMt,
                p.DaysInStore, p.ChargeableDays, p.StorageAccrued,
                p.Bags.Select(b => new BagLineDto(b.BagSizeId, b.BagSize, b.Kg, b.Made, b.Lost, b.Dispatched, b.OnHand, b.OnHandMt)).ToList());
        }).ToList();
    }

    [HttpGet("{fileNo}/movements")]
    public async Task<List<MovementDto>> Movements(string fileNo, CancellationToken ct) =>
        (await db.StockMovements.AsNoTracking().Include(m => m.BagSize).Where(m => m.FileNo == fileNo)
            .OrderByDescending(m => m.OccurredOn).ThenByDescending(m => m.Id).Take(200).ToListAsync(ct))
        .Select(m => m.ToDto()).ToList();

    [HttpPost("bagging")]
    [Authorize(Policy = Permissions.PostBagging)]
    public async Task<MovementDto> Bagging(BaggingRequest request, CancellationToken ct) =>
        (await operations.PostBaggingAsync(request.FileNo, request.BagSizeId, request.Shift, request.BulkMt, request.Bags, CurrentUser, ct)).ToDto();

    [HttpPost("rebagging")]
    [Authorize(Policy = Permissions.PostRebagging)]
    public async Task<MovementDto> Rebagging(RebaggingRequest request, CancellationToken ct)
    {
        var m = await operations.PostRebaggingAsync(request.FileNo, request.BagSizeId, request.TornBags, request.RebaggedBags, CurrentUser, ct);
        await tariffStatus.RefreshAsync([request.FileNo], ct);
        return m.ToDto();
    }

    /// <summary>Close bagging. Returns 409 <c>bulk_remaining</c> while bulk is on hand unless <c>force=true</c>.</summary>
    [HttpPost("{fileNo}/close-bagging")]
    [Authorize(Policy = Permissions.CloseBagging)]
    public async Task<IActionResult> CloseBagging(string fileNo, [FromQuery] bool force, CancellationToken ct)
    {
        var f = await operations.CloseBaggingAsync(fileNo, force, ct);
        await tariffStatus.RefreshAsync([fileNo], ct);
        var p = await stock.GetPositionAsync(fileNo, ct);
        return Ok(new { f.FileNo, f.BaggingClosed, f.BaggingClosedOn, p.ReceivedMt });
    }
}
