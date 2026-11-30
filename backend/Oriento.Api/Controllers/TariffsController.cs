using Oriento.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>Tariffs, billing rules and direct cost rates. Changes apply to invoices not yet raised.</summary>
[Route("api/tariffs")]
[Authorize(Policy = Permissions.Staff)]
public class TariffsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<TariffDto> Get(CancellationToken ct) => ToDto(await LoadAsync(ct));

    [HttpPut]
    [Authorize(Policy = Permissions.ManageTariffs)]
    public async Task<TariffDto> Update(TariffDto d, CancellationToken ct)
    {
        var t = await LoadAsync(ct);
        t.HandlingRate = d.HandlingRate;
        t.AdvancePct = d.AdvancePct;
        t.AdvanceBasis = d.AdvanceBasis;
        t.TrueUp = d.TrueUp;
        t.StorageRate = d.StorageRate;
        t.FreeDays = d.FreeDays;
        t.BagKg = d.BagKg;
        t.TolerancePct = d.TolerancePct;
        t.DischargeLabourPerMt = d.DischargeLabourPerMt;
        t.BaggingLabourPerBag = d.BaggingLabourPerBag;
        t.RebaggingLabourPerBag = d.RebaggingLabourPerBag;
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    private async Task<Tariff> LoadAsync(CancellationToken ct)
    {
        var t = await db.Tariffs.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (t is null) { t = new Tariff(); db.Tariffs.Add(t); }
        return t;
    }

    private static TariffDto ToDto(Tariff t) => new(t.HandlingRate, t.AdvancePct, t.AdvanceBasis, t.TrueUp, t.StorageRate, t.FreeDays,
        t.BagKg, t.TolerancePct, t.DischargeLabourPerMt, t.BaggingLabourPerBag, t.RebaggingLabourPerBag);
}

[Route("api/lookups")]
[Authorize(Policy = Permissions.Staff)]
public class LookupsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<LookupsDto> Get(CancellationToken ct) => new(
        DocumentTypes.All, CostCategories.All,
        await db.Files.AsNoTracking().Select(f => f.Client).Distinct().OrderBy(x => x).ToArrayAsync(ct),
        await db.Files.AsNoTracking().Select(f => f.Vessel).Distinct().OrderBy(x => x).ToArrayAsync(ct));
}
