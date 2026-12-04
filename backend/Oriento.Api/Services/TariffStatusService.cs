using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;

namespace Oriento.Api.Services;

/// <summary>
/// Keeps each file's tariff status in step with its stock: a tariff becomes inactive once the file is fully
/// dispatched (bagging closed, everything received has left, nothing in bulk or in bags), and active again if
/// stock ever reappears. An inactive tariff can no longer be edited, but its rates still apply to any invoice
/// the file still needs (final, storage, recharges).
/// </summary>
public class TariffStatusService(AppDbContext db, StockService stock, IClock clock)
{
    public static bool FullyDispatched(bool baggingClosed, StockPosition p) =>
        baggingClosed && p.ReceivedMt > 0 && p.BulkOnHandMt <= 0.5m && p.BagsOnHand <= 0;

    /// <summary>Re-evaluates the given files (all files when null). Returns how many tariffs changed status.</summary>
    public async Task<int> RefreshAsync(IReadOnlyCollection<string>? fileNos = null, CancellationToken ct = default)
    {
        var q = db.FileTariffs.AsQueryable();
        if (fileNos is not null) q = q.Where(t => fileNos.Contains(t.FileNo));
        var tariffs = await q.ToListAsync(ct);
        if (tariffs.Count == 0) return 0;

        var nos = tariffs.Select(t => t.FileNo).ToList();
        var closed = await db.Files.AsNoTracking().Where(f => nos.Contains(f.FileNo)).ToDictionaryAsync(f => f.FileNo, f => f.BaggingClosed, ct);
        var pos = await stock.GetPositionsAsync(nos, ct);
        var changed = 0;
        foreach (var t in tariffs)
        {
            var done = FullyDispatched(closed.GetValueOrDefault(t.FileNo), pos.GetValueOrDefault(t.FileNo) ?? StockPosition.Empty(t.FileNo));
            if (done && t.IsActive) { t.IsActive = false; t.InactivatedOn = clock.Today; changed++; }
            else if (!done && !t.IsActive) { t.IsActive = true; t.InactivatedOn = null; changed++; }
        }
        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }
}
