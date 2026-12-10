using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

/// <summary>The signed-in user, for maker-checker rules (id) and audit fields (name).</summary>
public record Actor(int Id, string Name);

/// <summary>
/// Warehouse transactions: bagging shifts (entered by one user, approved by another) and closing bagging for a file.
/// A bagging entry moves no stock until it is approved; bulk already held by pending entries cannot be entered twice.
/// </summary>
public class StockOperationsService(AppDbContext db, IClock clock, StockService stock)
{
    public async Task<List<BaggingEntryDto>> ListEntriesAsync(ApprovalStatus? status, string? fileNo, CancellationToken ct = default)
    {
        var q = db.BaggingEntries.AsNoTracking().Include(e => e.BagSize).AsQueryable();
        if (status is not null) q = q.Where(e => e.Status == status);
        if (!string.IsNullOrWhiteSpace(fileNo)) q = q.Where(e => e.FileNo == fileNo);
        var entries = await q.OrderByDescending(e => e.RequestedAt).Take(200).ToListAsync(ct);
        var nos = entries.Select(e => e.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().Include(f => f.Client).Include(f => f.Vessel).Where(f => nos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, ct);
        return entries.Select(e => ToDto(e, files.GetValueOrDefault(e.FileNo))).ToList();
    }

    /// <summary>Records a bagging shift for approval. Checks it against bulk on hand less bulk in other pending entries.</summary>
    public async Task<BaggingEntryDto> SubmitBaggingAsync(string fileNo, int bagSizeId, BaggingShift shift, decimal bulkMt, int bags, Actor by, CancellationToken ct = default)
    {
        if (bulkMt <= 0 || bags <= 0) throw new DomainException("Enter the bulk issued and the bags produced.");
        var size = await ActiveBagSizeAsync(bagSizeId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = await LockAsync(fileNo, ct);
        if (f.BaggingClosed) throw DomainException.Conflict($"Bagging is already closed on {fileNo}.");
        var pos = await stock.GetPositionAsync(fileNo, ct);
        var held = await db.BaggingEntries.Where(e => e.FileNo == fileNo && e.Status == ApprovalStatus.Pending).SumAsync(e => e.BulkMt, ct);
        var free = pos.BulkOnHandMt - held;
        if (bulkMt > free + 0.000001m)
            throw new DomainException(held > 0
                ? $"Only {free:N2} MT bulk is free on {fileNo}: {pos.BulkOnHandMt:N2} MT on hand, {held:N2} MT already in bagging awaiting approval."
                : $"Only {pos.BulkOnHandMt:N2} MT bulk on hand on {fileNo}.");
        CheckLoss(bulkMt, bags, size);

        var e = new BaggingEntry
        {
            FileNo = fileNo, OccurredOn = clock.Today, Shift = shift, BagSizeId = size.Id, BulkMt = bulkMt, Bags = bags,
            RequestedById = by.Id, RequestedBy = by.Name, RequestedAt = clock.Now
        };
        db.BaggingEntries.Add(e);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        e.BagSize = size;
        return ToDto(e, await FileAsync(fileNo, ct));
    }

    /// <summary>Approves a pending bagging entry and posts it to the stock ledger. The approver must not be the user who entered it.</summary>
    public async Task<BaggingEntryDto> ApproveBaggingAsync(int id, Actor by, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await LockEntryAsync(id, ct);
        if (e.RequestedById == by.Id)
            throw new DomainException("You entered this bagging, so another user must approve it.", StatusCodes.Status403Forbidden);
        var f = await LockAsync(e.FileNo, ct);
        if (f.BaggingClosed) throw DomainException.Conflict($"Bagging is already closed on {e.FileNo}. Reject this entry instead.");
        var size = await db.BagSizes.AsNoTracking().SingleAsync(b => b.Id == e.BagSizeId, ct);
        var pos = await stock.GetPositionAsync(e.FileNo, ct);
        if (e.BulkMt > pos.BulkOnHandMt + 0.000001m)
            throw DomainException.Conflict($"Only {pos.BulkOnHandMt:N2} MT bulk is now on hand on {e.FileNo}, less than the {e.BulkMt:N2} MT on this entry. Reject it and enter it again.");
        var loss = CheckLoss(e.BulkMt, e.Bags, size);

        var m = new StockMovement
        {
            FileNo = e.FileNo, OccurredOn = e.OccurredOn, Kind = MovementKind.Bagging,
            Reference = $"Bagging · {e.Shift} shift · {size.Name} · approved by {by.Name}",
            BagSizeId = size.Id, Shift = e.Shift, BulkToBagMt = e.BulkMt, BagsMade = e.Bags, LossMt = loss, RecordedBy = e.RequestedBy
        };
        db.StockMovements.Add(m);
        await db.SaveChangesAsync(ct);
        e.Status = ApprovalStatus.Approved;
        e.DecidedById = by.Id;
        e.DecidedBy = by.Name;
        e.DecidedAt = clock.Now;
        e.MovementId = m.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        e.BagSize = size;
        return ToDto(e, await FileAsync(e.FileNo, ct));
    }

    /// <summary>Rejects a pending entry (an approver, with a reason) or withdraws it (the user who entered it).</summary>
    public async Task<BaggingEntryDto> RejectBaggingAsync(int id, string? reason, Actor by, bool mayApprove, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await LockEntryAsync(id, ct);
        var own = e.RequestedById == by.Id;
        if (!own && !mayApprove) throw new DomainException("Your role cannot reject bagging entered by someone else.", StatusCodes.Status403Forbidden);
        if (!own && string.IsNullOrWhiteSpace(reason)) throw new DomainException("Enter a reason for rejecting.");
        e.Status = ApprovalStatus.Rejected;
        e.DecidedById = by.Id;
        e.DecidedBy = by.Name;
        e.DecidedAt = clock.Now;
        e.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Withdrawn by the user who entered it" : reason.Trim();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        e.BagSize = await db.BagSizes.AsNoTracking().SingleAsync(b => b.Id == e.BagSizeId, ct);
        return ToDto(e, await FileAsync(e.FileNo, ct));
    }

    /// <summary>
    /// Closes bagging and confirms the received quantity, which releases the final invoice.
    /// Refuses while bagging entries await approval, and (409, code <c>bulk_remaining</c>) while bulk is still on hand
    /// unless <paramref name="force"/> is set. Nothing on the file changes when the close is refused.
    /// </summary>
    public async Task<CargoFile> CloseBaggingAsync(string fileNo, bool force, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = await LockAsync(fileNo, ct);
        if (f.BaggingClosed) throw DomainException.Conflict($"Bagging is already closed on {fileNo}.");
        var pending = await db.BaggingEntries.CountAsync(e => e.FileNo == fileNo && e.Status == ApprovalStatus.Pending, ct);
        if (pending > 0) throw DomainException.Conflict($"{pending} bagging entr{(pending == 1 ? "y is" : "ies are")} awaiting approval on {fileNo}. Approve or reject {(pending == 1 ? "it" : "them")} first.");
        var pos = await stock.GetPositionAsync(fileNo, ct);
        if (pos.ReceivedMt <= 0) throw new DomainException($"Nothing has been received on {fileNo} yet.");
        if (pos.BulkOnHandMt > 0.5m && !force)
            throw DomainException.Conflict($"{pos.BulkOnHandMt:N2} MT is still in bulk on {fileNo}. Close bagging anyway?", "bulk_remaining");

        f.DischargeDone = true;
        f.BaggingClosed = true;
        f.BaggingClosedOn = clock.Today;
        f.DischargedMt = Math.Max(f.DischargedMt, pos.ReceivedMt);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return f;
    }

    private static decimal CheckLoss(decimal bulkMt, int bags, BagSize size)
    {
        var loss = bulkMt - bags * size.Mt;
        if (loss < 0) throw new DomainException($"{bags:N0} bags of {size.Name} weigh {bags * size.Mt:N2} MT, more than the {bulkMt:N2} MT issued. Check the bag size.");
        return loss;
    }

    private static BaggingEntryDto ToDto(BaggingEntry e, CargoFile? f) =>
        new(e.Id, e.FileNo, f?.Client?.Name ?? "", f?.Vessel?.Name ?? "", e.OccurredOn, e.Shift, e.BagSizeId, e.BagSize?.Name ?? "", e.BagSize?.Kg ?? 0,
            e.BulkMt, e.Bags, e.BulkMt - e.Bags * (e.BagSize?.Mt ?? 0), e.Status, e.RequestedById, e.RequestedBy, e.RequestedAt,
            e.DecidedBy, e.DecidedAt, e.RejectReason);

    private Task<CargoFile?> FileAsync(string fileNo, CancellationToken ct) =>
        db.Files.AsNoTracking().Include(f => f.Client).Include(f => f.Vessel).SingleOrDefaultAsync(f => f.FileNo == fileNo, ct);

    private async Task<BagSize> ActiveBagSizeAsync(int id, CancellationToken ct)
    {
        var s = await db.BagSizes.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw DomainException.NotFound("Bag size");
        if (!s.IsActive) throw new DomainException($"Bag size {s.Name} is no longer in use.");
        return s;
    }

    private async Task<BaggingEntry> LockEntryAsync(int id, CancellationToken ct)
    {
        var e = (await db.BaggingEntries.FromSqlInterpolated($"SELECT * FROM \"BaggingEntries\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound("Bagging entry");
        if (e.Status != ApprovalStatus.Pending) throw DomainException.Conflict($"This bagging entry was already {e.Status.ToString().ToLowerInvariant()} by {e.DecidedBy}.");
        return e;
    }

    private async Task<CargoFile> LockAsync(string fileNo, CancellationToken ct) =>
        (await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = {fileNo} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
        ?? throw DomainException.NotFound($"File {fileNo}");
}
