using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

/// <summary>
/// Fills empty master-data lists with the standard values and makes sure the tariff defaults row exists.
/// Runs on every start-up; lists that already have rows are left alone.
/// </summary>
public static class MasterDataSeeder
{
    public static async Task EnsureAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (!await db.Products.AnyAsync(ct))
            db.Products.AddRange(MasterDefaults.Products.Select(n => new Product { Name = n }));
        if (!await db.BagSizes.AnyAsync(ct))
            db.BagSizes.AddRange(MasterDefaults.BagSizes.Select(b => new BagSize { Name = b.Name, Kg = b.Kg }));
        if (!await db.CostCategories.AnyAsync(ct))
            db.CostCategories.AddRange(MasterDefaults.CostCategories.Select(n => new CostCategory { Name = n }));
        if (!await db.DocumentTypes.AnyAsync(ct))
            db.DocumentTypes.AddRange(MasterDefaults.DocumentTypes.Select(n => new DocumentType { Name = n }));
        if (!await db.PortCharges.AnyAsync(ct))
            db.PortCharges.AddRange(MasterDefaults.PortCharges.Select(n => new PortCharge { Name = n }));
        await db.SaveChangesAsync(ct);

        if (!await db.Settings.AnyAsync(ct))
        {
            db.Settings.Add(new SystemSettings());
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Tariffs.AnyAsync(ct))
        {
            var bag = await db.BagSizes.OrderBy(b => b.Kg == 50 ? 0 : 1).ThenBy(b => b.Kg).FirstAsync(ct);
            db.Tariffs.Add(new Tariff { DefaultBagSizeId = bag.Id });
            await db.SaveChangesAsync(ct);
        }
    }
}
