using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;

namespace Oriento.Api.Services;

public record BagLine(int BagSizeId, string BagSize, int Kg, int Made, int Lost, int Dispatched, int OnHand)
{
    public decimal OnHandMt => OnHand * Kg / 1000m;
}

public record StockPosition(
    string FileNo,
    decimal ReceivedMt, decimal BulkToBagMt, int BagsMade, decimal LossMt, int TornBags, int RebaggedBags,
    decimal BulkOutMt, int BagsOut,
    decimal BulkOnHandMt, int BagsOnHand, decimal BaggedOnHandMt, decimal OnHandMt, decimal DispatchedMt,
    decimal ReconDiffMt, bool Reconciles,
    int DaysInStore, int ChargeableDays, decimal StorageAccrued, decimal StoragePerDay,
    IReadOnlyList<BagLine> Bags)
{
    public static StockPosition Empty(string fileNo) =>
        new(fileNo, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, true, 0, 0, 0, 0, []);

    public int BagsOnHandOf(int bagSizeId) => Bags.FirstOrDefault(b => b.BagSizeId == bagSizeId)?.OnHand ?? 0;
}

/// <summary>
/// Derives balances per bag size, reconciliation and daily storage accrual from the stock ledger,
/// using each file's own storage rate and free days.
/// </summary>
public class StockService(AppDbContext db, IClock clock, TariffService tariffs)
{
    public async Task<StockPosition> GetPositionAsync(string fileNo, CancellationToken ct = default) =>
        (await GetPositionsAsync([fileNo], ct)).GetValueOrDefault(fileNo) ?? StockPosition.Empty(fileNo);

    public async Task<Dictionary<string, StockPosition>> GetPositionsAsync(IReadOnlyCollection<string>? fileNos = null, CancellationToken ct = default)
    {
        var filesQ = db.Files.AsNoTracking();
        var movesQ = db.StockMovements.AsNoTracking();
        if (fileNos is not null)
        {
            filesQ = filesQ.Where(f => fileNos.Contains(f.FileNo));
            movesQ = movesQ.Where(m => fileNos.Contains(m.FileNo));
        }

        var files = await filesQ.Select(f => new { f.FileNo, f.FirstReceiptOn }).ToListAsync(ct);
        var moves = (await movesQ.ToListAsync(ct)).ToLookup(m => m.FileNo);
        var fileTariffs = await tariffs.ForFilesAsync(files.Select(f => f.FileNo).ToList(), ct);
        var sizes = await tariffs.BagSizesAsync(ct);

        return files.ToDictionary(f => f.FileNo,
            f => Compute(f.FileNo, f.FirstReceiptOn, moves[f.FileNo], fileTariffs[f.FileNo], sizes, clock.Today));
    }

    private static decimal Mt(StockMovement m, IReadOnlyDictionary<int, BagSize> sizes) =>
        m.BagSizeId is int id && sizes.TryGetValue(id, out var s) ? s.Mt : 0;

    public static decimal OnHandDelta(StockMovement m, IReadOnlyDictionary<int, BagSize> sizes) =>
        m.ReceivedMt - m.BulkToBagMt - m.BulkOutMt
        + (m.BagsMade - (m.TornBags - m.RebaggedBags) - m.BagsOut) * Mt(m, sizes);

    public static StockPosition Compute(string fileNo, DateOnly? firstReceipt, IEnumerable<StockMovement> movements,
        FileTariff t, IReadOnlyDictionary<int, BagSize> sizes, DateOnly today)
    {
        var list = movements.OrderBy(m => m.OccurredOn).ToList();
        if (list.Count == 0) return StockPosition.Empty(fileNo);

        decimal received = list.Sum(m => m.ReceivedMt), toBag = list.Sum(m => m.BulkToBagMt), loss = list.Sum(m => m.LossMt), bulkOut = list.Sum(m => m.BulkOutMt);
        int made = list.Sum(m => m.BagsMade), torn = list.Sum(m => m.TornBags), rebag = list.Sum(m => m.RebaggedBags), bagsOut = list.Sum(m => m.BagsOut);

        var lines = list.Where(m => m.BagSizeId != null && (m.BagsMade != 0 || m.TornBags != 0 || m.BagsOut != 0))
            .GroupBy(m => m.BagSizeId!.Value)
            .Select(g =>
            {
                var s = sizes.GetValueOrDefault(g.Key);
                int mk = g.Sum(m => m.BagsMade), lost = g.Sum(m => m.TornBags - m.RebaggedBags), outB = g.Sum(m => m.BagsOut);
                return new BagLine(g.Key, s?.Name ?? $"#{g.Key}", s?.Kg ?? 0, mk, lost, outB, mk - lost - outB);
            })
            .OrderBy(l => l.Kg).ToList();

        var bulkOnHand = received - toBag - bulkOut;
        var bagsOnHand = lines.Sum(l => l.OnHand);
        var baggedOnHand = lines.Sum(l => l.OnHandMt);
        var onHand = bulkOnHand + baggedOnHand;
        var dispatched = bulkOut + lines.Sum(l => l.Dispatched * l.Kg / 1000m);
        var recon = received - (dispatched + onHand + loss);

        // Daily accrual: each day after the free period is charged on that day's closing balance.
        var start = firstReceipt ?? list[0].OccurredOn;
        var byDay = list.ToLookup(m => m.OccurredOn);
        decimal running = 0, storage = 0;
        var chargeable = 0;
        foreach (var m in list.Where(m => m.OccurredOn < start)) running += OnHandDelta(m, sizes);
        for (var d = start; d < today; d = d.AddDays(1))
        {
            foreach (var m in byDay[d]) running += OnHandDelta(m, sizes);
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
            daysInStore, chargeable, Money.R2(storage), Money.R2(perDay), lines);
    }
}

/// <summary>Tariff defaults, per-file tariffs and bag sizes.</summary>
public class TariffService(AppDbContext db)
{
    public async Task<Tariff> GetDefaultsAsync(CancellationToken ct = default) =>
        await db.Tariffs.AsNoTracking().SingleOrDefaultAsync(t => t.Id == 1, ct)
        ?? throw new DomainException("Tariff defaults are missing. Open Tariffs and save the defaults.");

    public async Task<FileTariff> ForFileAsync(string fileNo, CancellationToken ct = default) =>
        await db.FileTariffs.AsNoTracking().SingleOrDefaultAsync(t => t.FileNo == fileNo, ct)
        ?? throw new DomainException($"File {fileNo} has no tariff. Set it under Tariffs.");

    public async Task<Dictionary<string, FileTariff>> ForFilesAsync(IReadOnlyCollection<string> fileNos, CancellationToken ct = default)
    {
        var map = await db.FileTariffs.AsNoTracking().Where(t => fileNos.Contains(t.FileNo)).ToDictionaryAsync(t => t.FileNo, ct);
        var missing = fileNos.Where(n => !map.ContainsKey(n)).ToList();
        if (missing.Count > 0)
        {
            var d = await GetDefaultsAsync(ct);
            foreach (var n in missing) map[n] = FileTariff.FromDefaults(n, d);
        }
        return map;
    }

    public async Task<Dictionary<int, BagSize>> BagSizesAsync(CancellationToken ct = default) =>
        await db.BagSizes.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
}
