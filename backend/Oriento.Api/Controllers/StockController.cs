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
/// Receipt, bagging (by bag size and shift) and dispatch per file, reconciled from the stock ledger.
/// Bagging is entered by one user and posted to stock only when a different user approves it.
/// </summary>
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
        var pending = await db.BaggingEntries.AsNoTracking().Where(e => e.Status == ApprovalStatus.Pending)
            .GroupBy(e => e.FileNo).Select(g => new { g.Key, Count = g.Count(), Mt = g.Sum(e => e.BulkMt) })
            .ToDictionaryAsync(x => x.Key, ct);
        return files.Select(f =>
        {
            var p = pos[f.FileNo];
            var pe = pending.GetValueOrDefault(f.FileNo);
            return new StockRowDto(f.FileNo, f.Client!.Name, f.Product!.Name, f.Vessel!.Name, fileTariffs[f.FileNo].DefaultBagSizeId,
                p.ReceivedMt, p.BulkOnHandMt, p.BagsMade, p.BagsOnHand, p.BaggedOnHandMt, p.DispatchedMt, p.LossMt,
                p.TornBags, p.RebaggedBags, p.OnHandMt, f.BaggingClosed, p.Reconciles, p.ReconDiffMt,
                p.DaysInStore, p.ChargeableDays, p.StorageAccrued,
                p.Bags.Select(b => new BagLineDto(b.BagSizeId, b.BagSize, b.Kg, b.Made, b.Lost, b.Dispatched, b.OnHand, b.OnHandMt)).ToList(),
                pe?.Count ?? 0, pe?.Mt ?? 0);
        }).ToList();
    }

    [HttpGet("{fileNo}/movements")]
    public async Task<List<MovementDto>> Movements(string fileNo, CancellationToken ct) =>
        (await db.StockMovements.AsNoTracking().Include(m => m.BagSize).Where(m => m.FileNo == fileNo)
            .OrderByDescending(m => m.OccurredOn).ThenByDescending(m => m.Id).Take(200).ToListAsync(ct))
        .Select(m => m.ToDto()).ToList();

    /// <summary>Enters a bagging shift for approval. Stock does not change until another user approves it.</summary>
    [HttpPost("bagging")]
    [Authorize(Policy = Permissions.PostBagging)]
    public Task<BaggingEntryDto> Bagging(BaggingRequest request, CancellationToken ct) =>
        operations.SubmitBaggingAsync(request.FileNo, request.BagSizeId, request.Shift, request.BulkMt, request.Bags, Actor, ct);

    /// <summary>Bagging entries, newest first: pending ones by default.</summary>
    [HttpGet("bagging")]
    public Task<List<BaggingEntryDto>> BaggingEntries([FromQuery] ApprovalStatus? status, [FromQuery] string? fileNo, CancellationToken ct) =>
        operations.ListEntriesAsync(status, fileNo, ct);

    [HttpPost("bagging/{id:int}/approve")]
    [Authorize(Policy = Permissions.ApproveBagging)]
    public async Task<BaggingEntryDto> ApproveBagging(int id, CancellationToken ct)
    {
        var e = await operations.ApproveBaggingAsync(id, Actor, ct);
        await tariffStatus.RefreshAsync([e.FileNo], ct);
        return e;
    }

    /// <summary>Rejects a pending entry (approvers, with a reason) or withdraws it (the user who entered it).</summary>
    [HttpPost("bagging/{id:int}/reject")]
    public Task<BaggingEntryDto> RejectBagging(int id, DecisionRequest request, CancellationToken ct) =>
        operations.RejectBaggingAsync(id, request.Reason, Actor, User.Can(Permissions.ApproveBagging), ct);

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
