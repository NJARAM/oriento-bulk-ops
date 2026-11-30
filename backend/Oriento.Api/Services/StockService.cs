using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;

namespace Oriento.Api.Services;

public record StockPosition(
    string FileNo,
    decimal ReceivedMt, decimal BulkToBagMt, int BagsMade, decimal LossMt, int TornBags, int RebaggedBags,
    decimal BulkOutMt, int BagsOut,
    decimal BulkOnHandMt, int BagsOnHand, decimal BaggedOnHandMt, decimal OnHandMt, decimal DispatchedMt,
    decimal ReconDiffMt, bool Reconciles,
    int DaysInStore, int ChargeableDays, decimal StorageAccrued, decimal StoragePerDay)
{
    public static StockPosition Empty(string fileNo) =>
        new(fileNo, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, true, 0, 0, 0, 0);
}

/// <summary>Derives balances, reconciliation and daily storage accrual from the stock ledger.</summary>
public class StockService(AppDbContext db, IClock clock, TariffService tariffs)
{
    public async Task<StockPosition> GetPositionAsync(string fileNo, CancellationToken ct = default) =>
        (await GetPositionsAsync([fileNo], ct)).GetValueOrDefault(fileNo) ?? StockPosition.Empty(fileNo);

    public async Task<Dictionary<string, StockPosition>> GetPositionsAsync(IReadOnlyCollection<string>? fileNos = null, CancellationToken ct = default)
    {
        var tariff = await tariffs.GetAsync(ct);
        var filesQ = db.Files.AsNoTracking();
        var movesQ = db.StockMovements.AsNoTracking();
        if (fileNos is not null)
        {
            filesQ = filesQ.Where(f => fileNos.Contains(f.FileNo));
            movesQ = movesQ.Where(m => fileNos.Contains(m.FileNo));
        }

        var files = await filesQ.Select(f => new { f.FileNo, f.FirstReceiptOn }).ToListAsync(ct);
        var moves = (await movesQ.ToListAsync(ct)).ToLookup(m => m.FileNo);

        return files.ToDictionary(f => f.FileNo, f => Compute(f.FileNo, f.FirstReceiptOn, moves[f.FileNo], tariff, clock.Today));
    }

    public static decimal OnHandDelta(StockMovement m, decimal bagMt) =>
        m.ReceivedMt - m.BulkToBagMt - m.BulkOutMt
        + (m.BagsMade - (m.TornBags - m.RebaggedBags) - m.BagsOut) * bagMt;

    public static StockPosition Compute(string fileNo, DateOnly? firstReceipt, IEnumerable<StockMovement> movements, Tariff t, DateOnly today)
    {
        var list = movements.OrderBy(m => m.OccurredOn).ToList();
        if (list.Count == 0) return StockPosition.Empty(fileNo);

        var bm = t.BagMt;
        decimal received = list.Sum(m => m.ReceivedMt), toBag = list.Sum(m => m.BulkToBagMt), loss = list.Sum(m => m.LossMt), bulkOut = list.Sum(m => m.BulkOutMt);
        int made = list.Sum(m => m.BagsMade), torn = list.Sum(m => m.TornBags), rebag = list.Sum(m => m.RebaggedBags), bagsOut = list.Sum(m => m.BagsOut);

        var bulkOnHand = received - toBag - bulkOut;
        var bagsOnHand = made - (torn - rebag) - bagsOut;
        var baggedOnHand = bagsOnHand * bm;
        var onHand = bulkOnHand + baggedOnHand;
        var dispatched = bulkOut + bagsOut * bm;
        var recon = received - (dispatched + onHand + loss);

        // Daily accrual: each day after the free period is charged on that day's closing balance.
        var start = firstReceipt ?? list[0].OccurredOn;
        var byDay = list.ToLookup(m => m.OccurredOn);
        decimal running = 0, storage = 0;
        var chargeable = 0;
        foreach (var m in list.Where(m => m.OccurredOn < start)) running += OnHandDelta(m, bm);
        for (var d = start; d < today; d = d.AddDays(1))
        {
            foreach (var m in byDay[d]) running += OnHandDelta(m, bm);
            if (d.DayNumber - start.DayNumber >= t.FreeDays)
            {
                storage += Math.Max(0, running) * t.StorageRate;
                chargeable++;
            }
        }
        var daysInStore = Math.Max(0, today.DayNumber - start.DayNumber);
        var perDay = daysInStore >= t.FreeDays ? onHand * t.StorageRate : 0;

        return new StockPosition(fileNo, received, toBag, made, loss, torn, rebag, bulkOut, bagsOut,
            bulkOnHand, bagsOnHand, baggedOnHand, onHand, dispatched,
            Math.Round(recon, 3), Math.Abs(recon) < 0.5m,
            daysInStore, chargeable, Money.R2(storage), Money.R2(perDay));
    }

    /// <summary>Bags already released against each release order (from the ledger).</summary>
    public async Task<Dictionary<string, int>> ReleasedBagsAsync(IReadOnlyCollection<string> releaseOrders, CancellationToken ct = default) =>
        await db.StockMovements.AsNoTracking()
            .Where(m => m.ReleaseOrderNo != null && releaseOrders.Contains(m.ReleaseOrderNo))
            .GroupBy(m => m.ReleaseOrderNo!)
            .Select(g => new { g.Key, Bags = g.Sum(m => m.BagsOut) })
            .ToDictionaryAsync(x => x.Key, x => x.Bags, ct);
}

public class TariffService(AppDbContext db)
{
    public async Task<Tariff> GetAsync(CancellationToken ct = default) =>
        await db.Tariffs.AsNoTracking().SingleOrDefaultAsync(t => t.Id == 1, ct) ?? new Tariff();
}
