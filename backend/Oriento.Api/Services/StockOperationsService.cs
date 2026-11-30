using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;

namespace Oriento.Api.Services;

/// <summary>Warehouse transactions: bagging shifts, rebagging of torn bags, and closing bagging for a file.</summary>
public class StockOperationsService(AppDbContext db, IClock clock, StockService stock, TariffService tariffs)
{
    public async Task<StockMovement> PostBaggingAsync(string fileNo, decimal bulkMt, int bags, string user, CancellationToken ct = default)
    {
        if (bulkMt <= 0 || bags <= 0) throw new DomainException("Enter the bulk issued and the bags produced.");
        var tariff = await tariffs.GetAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = await LockAsync(fileNo, ct);
        if (f.BaggingClosed) throw DomainException.Conflict($"Bagging is already closed on {fileNo}.");
        var pos = await stock.GetPositionAsync(fileNo, ct);
        if (bulkMt > pos.BulkOnHandMt + 0.000001m) throw new DomainException($"Only {pos.BulkOnHandMt:N2} MT bulk on hand.");
        var loss = bulkMt - bags * tariff.BagMt;
        if (loss < 0) throw new DomainException("Bags produced weigh more than the bulk issued. Check the bag weight.");

        var m = new StockMovement
        {
            FileNo = fileNo, OccurredOn = clock.Today, Kind = MovementKind.Bagging, Reference = "Bagging shift",
            BulkToBagMt = bulkMt, BagsMade = bags, LossMt = loss, RecordedBy = user
        };
        db.StockMovements.Add(m);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return m;
    }

    public async Task<StockMovement> PostRebaggingAsync(string fileNo, int torn, int rebagged, string supervisor, CancellationToken ct = default)
    {
        if (torn <= 0 || rebagged < 0 || rebagged > torn) throw new DomainException("Rebagged bags must be between 0 and the torn bags found.");
        var tariff = await tariffs.GetAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(fileNo, ct);
        var pos = await stock.GetPositionAsync(fileNo, ct);
        if (torn > pos.BagsOnHand) throw new DomainException($"Only {pos.BagsOnHand:N0} bags in stock.");

        var m = new StockMovement
        {
            FileNo = fileNo, OccurredOn = clock.Today, Kind = MovementKind.Rebagging, Reference = "Rebagging",
            TornBags = torn, RebaggedBags = rebagged, LossMt = (torn - rebagged) * tariff.BagMt, RecordedBy = supervisor
        };
        db.StockMovements.Add(m);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return m;
    }

    /// <summary>
    /// Closes bagging and confirms the received quantity, which releases the final invoice.
    /// Refuses (409, code <c>bulk_remaining</c>) while bulk is still on hand unless <paramref name="force"/> is set.
    /// Nothing on the file changes when the close is refused.
    /// </summary>
    public async Task<CargoFile> CloseBaggingAsync(string fileNo, bool force, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = await LockAsync(fileNo, ct);
        if (f.BaggingClosed) throw DomainException.Conflict($"Bagging is already closed on {fileNo}.");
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

    private async Task<CargoFile> LockAsync(string fileNo, CancellationToken ct) =>
        (await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = {fileNo} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
        ?? throw DomainException.NotFound($"File {fileNo}");
}
