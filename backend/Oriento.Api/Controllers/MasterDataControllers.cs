using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>
/// List, add, edit, deactivate and delete for one master-data list. Every staff member can read;
/// writing needs <see cref="WritePermission"/>. A row that is in use cannot be deleted, only deactivated,
/// so history keeps pointing at it.
/// </summary>
[Authorize(Policy = Permissions.Staff)]
public abstract class MasterDataController<TEntity, TDto, TSave>(AppDbContext db) : ApiControllerBase
    where TEntity : class, IMasterData, new()
{
    protected AppDbContext Db { get; } = db;
    protected abstract DbSet<TEntity> Set { get; }
    protected abstract string Label { get; }
    protected virtual string WritePermission => Permissions.ManageMasterData;
    protected abstract Task<HashSet<int>> UsedIdsAsync(CancellationToken ct);
    protected abstract TDto ToDto(TEntity e, bool inUse);
    protected abstract string NameOf(TSave r);
    protected abstract void Apply(TEntity e, TSave r);
    protected virtual IQueryable<TEntity> Ordered(IQueryable<TEntity> q) => q.OrderBy(x => x.Name);
    /// <summary>Extra rules for an edit, e.g. a bag size's weight is fixed once used.</summary>
    protected virtual void ValidateUpdate(TEntity current, TSave r, bool inUse) { }

    [HttpGet]
    public async Task<List<TDto>> List(CancellationToken ct)
    {
        var used = await UsedIdsAsync(ct);
        return (await Ordered(Set.AsNoTracking()).ToListAsync(ct)).Select(e => ToDto(e, used.Contains(e.Id))).ToList();
    }

    [HttpPost]
    public async Task<TDto> Create(TSave r, CancellationToken ct)
    {
        EnsureCanWrite();
        var name = await CheckNameAsync(NameOf(r), null, ct);
        var e = new TEntity();
        Apply(e, r);
        e.Name = name;
        Set.Add(e);
        await SaveAsync(ct);
        return ToDto(e, false);
    }

    [HttpPut("{id:int}")]
    public async Task<TDto> Update(int id, TSave r, CancellationToken ct)
    {
        EnsureCanWrite();
        var e = await Set.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw DomainException.NotFound(Label);
        var name = await CheckNameAsync(NameOf(r), id, ct);
        var inUse = (await UsedIdsAsync(ct)).Contains(id);
        ValidateUpdate(e, r, inUse);
        Apply(e, r);
        e.Name = name;
        await SaveAsync(ct);
        return ToDto(e, inUse);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        EnsureCanWrite();
        var e = await Set.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw DomainException.NotFound(Label);
        if ((await UsedIdsAsync(ct)).Contains(id))
            throw DomainException.Conflict($"{Label} {e.Name} is in use, so it cannot be deleted. Deactivate it instead.");
        Set.Remove(e);
        await SaveAsync(ct);
        return NoContent();
    }

    private void EnsureCanWrite()
    {
        if (!User.Can(WritePermission)) throw Forbidden($"Your role cannot change the {Label.ToLowerInvariant()} list.");
    }

    private async Task<string> CheckNameAsync(string name, int? id, CancellationToken ct)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length == 0) throw new DomainException("Enter a name.");
        if (await Set.AnyAsync(x => x.Id != id && x.Name.ToLower() == clean.ToLower(), ct))
            throw DomainException.Conflict($"{Label} {clean} already exists.");
        return clean;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await Db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw DomainException.Conflict($"Another {Label.ToLowerInvariant()} already uses that value.");
        }
    }

    protected static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

[Route("api/master/clients")]
public class ClientsController(AppDbContext db) : MasterDataController<Client, ClientDto, SaveClientRequest>(db)
{
    protected override DbSet<Client> Set => Db.Clients;
    protected override string Label => "Client";
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.Files.Select(f => f.ClientId)
            .Union(Db.Invoices.Select(i => i.ClientId))
            .Union(Db.Users.Where(u => u.ClientId != null).Select(u => u.ClientId!.Value))
            .ToListAsync(ct)).ToHashSet();
    protected override ClientDto ToDto(Client e, bool inUse) =>
        new(e.Id, e.Name, e.Code, e.ContactPerson, e.Phone, e.Email, e.Address, e.TaxNumber, e.IsActive, inUse);
    protected override string NameOf(SaveClientRequest r) => r.Name;
    protected override void Apply(Client e, SaveClientRequest r)
    {
        e.Code = Clean(r.Code)?.ToUpperInvariant();
        e.ContactPerson = Clean(r.ContactPerson);
        e.Phone = Clean(r.Phone);
        e.Email = Clean(r.Email);
        e.Address = Clean(r.Address);
        e.TaxNumber = Clean(r.TaxNumber);
        e.IsActive = r.IsActive;
    }
}

[Route("api/master/products")]
public class ProductsController(AppDbContext db) : MasterDataController<Product, ProductDto, SaveProductRequest>(db)
{
    protected override DbSet<Product> Set => Db.Products;
    protected override string Label => "Product";
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.Files.Select(f => f.ProductId).Distinct().ToListAsync(ct)).ToHashSet();
    protected override ProductDto ToDto(Product e, bool inUse) => new(e.Id, e.Name, e.Description, e.IsActive, inUse);
    protected override string NameOf(SaveProductRequest r) => r.Name;
    protected override void Apply(Product e, SaveProductRequest r) { e.Description = Clean(r.Description); e.IsActive = r.IsActive; }
}

[Route("api/master/vessels")]
public class VesselsController(AppDbContext db) : MasterDataController<Vessel, VesselDto, SaveVesselRequest>(db)
{
    protected override DbSet<Vessel> Set => Db.Vessels;
    protected override string Label => "Vessel";
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.Files.Select(f => f.VesselId).Union(Db.VesselCosts.Select(c => c.VesselId)).ToListAsync(ct)).ToHashSet();
    protected override VesselDto ToDto(Vessel e, bool inUse) => new(e.Id, e.Name, e.ImoNumber, e.IsActive, inUse);
    protected override string NameOf(SaveVesselRequest r) => r.Name;
    protected override void Apply(Vessel e, SaveVesselRequest r) { e.ImoNumber = Clean(r.ImoNumber); e.IsActive = r.IsActive; }
}

[Route("api/master/bag-sizes")]
public class BagSizesController(AppDbContext db) : MasterDataController<BagSize, BagSizeDto, SaveBagSizeRequest>(db)
{
    protected override DbSet<BagSize> Set => Db.BagSizes;
    protected override string Label => "Bag size";
    protected override IQueryable<BagSize> Ordered(IQueryable<BagSize> q) => q.OrderBy(x => x.Kg);
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.StockMovements.Where(m => m.BagSizeId != null).Select(m => m.BagSizeId!.Value)
            .Union(Db.Tickets.Where(t => t.BagSizeId != null).Select(t => t.BagSizeId!.Value))
            .Union(Db.FileTariffs.Select(t => t.DefaultBagSizeId))
            .Union(Db.Tariffs.Select(t => t.DefaultBagSizeId))
            .ToListAsync(ct)).ToHashSet();
    protected override BagSizeDto ToDto(BagSize e, bool inUse) => new(e.Id, e.Name, e.Kg, e.IsActive, inUse);
    protected override string NameOf(SaveBagSizeRequest r) => r.Name;
    protected override void ValidateUpdate(BagSize current, SaveBagSizeRequest r, bool inUse)
    {
        if (inUse && current.Kg != r.Kg)
            throw DomainException.Conflict($"{current.Name} is already used in stock records, so its weight cannot change. Add a new bag size instead.");
    }
    protected override void Apply(BagSize e, SaveBagSizeRequest r) { e.Kg = r.Kg; e.IsActive = r.IsActive; }
}

[Route("api/master/cost-categories")]
public class CostCategoriesController(AppDbContext db) : MasterDataController<CostCategory, NamedItemDto, SaveNamedItemRequest>(db)
{
    protected override DbSet<CostCategory> Set => Db.CostCategories;
    protected override string Label => "Cost category";
    protected override string WritePermission => Permissions.ManageCosts;
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.VesselCosts.Select(c => c.CostCategoryId).Distinct().ToListAsync(ct)).ToHashSet();
    protected override NamedItemDto ToDto(CostCategory e, bool inUse) => new(e.Id, e.Name, e.IsActive, inUse);
    protected override string NameOf(SaveNamedItemRequest r) => r.Name;
    protected override void Apply(CostCategory e, SaveNamedItemRequest r) => e.IsActive = r.IsActive;
}

[Route("api/master/document-types")]
public class DocumentTypesController(AppDbContext db) : MasterDataController<DocumentType, NamedItemDto, SaveNamedItemRequest>(db)
{
    protected override DbSet<DocumentType> Set => Db.DocumentTypes;
    protected override string Label => "Document type";
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.Documents.Select(d => d.DocumentTypeId).Distinct().ToListAsync(ct)).ToHashSet();
    protected override NamedItemDto ToDto(DocumentType e, bool inUse) => new(e.Id, e.Name, e.IsActive, inUse);
    protected override string NameOf(SaveNamedItemRequest r) => r.Name;
    protected override void Apply(DocumentType e, SaveNamedItemRequest r) => e.IsActive = r.IsActive;
}

[Route("api/master/port-charges")]
public class PortChargesController(AppDbContext db) : MasterDataController<PortCharge, NamedItemDto, SaveNamedItemRequest>(db)
{
    protected override DbSet<PortCharge> Set => Db.PortCharges;
    protected override string Label => "Port charge";
    protected override string WritePermission => Permissions.ManageCosts;
    protected override IQueryable<PortCharge> Ordered(IQueryable<PortCharge> q) => q.OrderBy(x => x.Id);
    protected override async Task<HashSet<int>> UsedIdsAsync(CancellationToken ct) =>
        (await Db.Reimbursables.Where(r => r.PortChargeId != null).Select(r => r.PortChargeId!.Value).Distinct().ToListAsync(ct)).ToHashSet();
    protected override NamedItemDto ToDto(PortCharge e, bool inUse) => new(e.Id, e.Name, e.IsActive, inUse);
    protected override string NameOf(SaveNamedItemRequest r) => r.Name;
    protected override void Apply(PortCharge e, SaveNamedItemRequest r) => e.IsActive = r.IsActive;
}
