using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Handling and storage billing per file (at the file's own rates), reimbursable recharges, invoices and journals.</summary>
[Route("api/billing")]
[Authorize(Policy = Permissions.Staff)]
public class BillingController(AppDbContext db, BillingService billing, StockService stock, IClock clock) : ApiControllerBase
{
    [HttpGet("files")]
    public async Task<List<FileBillingDto>> Files(CancellationToken ct)
    {
        var files = await db.Files.AsNoTracking().WithDetails().OrderBy(f => f.FileNo).ToListAsync(ct);
        var sums = await billing.GetSummariesAsync(files, ct);
        var pos = await stock.GetPositionsAsync(files.Select(f => f.FileNo).ToList(), ct);
        return files.Select(f =>
        {
            var s = sums[f.FileNo];
            var p = pos[f.FileNo];
            var t = s.Tariff;
            return new FileBillingDto(f.FileNo, f.Client!.Name, f.Product!.Name, f.Vessel!.Name, f.BillsOfLading.Select(b => b.ToDto()).ToList(),
                s.HasTariff, s.HasTariff && t.IsActive,
                t.HandlingRate, t.AdvancePct, t.AdvanceBasis, t.TrueUp, t.StorageRate, t.FreeDays,
                p.ReceivedMt, f.BaggingClosed, s.Advance?.ToDto(), s.Final?.ToDto(),
                s.AdvanceBasisMt, s.AdvanceAmount, s.CanRaiseAdvance,
                s.BalancePart, s.TrueUp, s.FinalAmount, s.FinalIsCreditNote, s.CanRaiseFinal, s.FinalBlockedReason,
                s.ActualValue, s.StorageAccrued, s.StorageInvoiced, s.StorageOutstanding, p.ChargeableDays, s.CanRaiseStorage);
        }).ToList();
    }

    [HttpPost("files/{fileNo}/advance")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<InvoiceDto> RaiseAdvance(string fileNo, CancellationToken ct) => (await billing.RaiseAdvanceAsync(fileNo, ct)).ToDto();

    /// <summary>Raises the final invoice, or a credit note when the advance exceeded actual handling.</summary>
    [HttpPost("files/{fileNo}/final")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<InvoiceDto> RaiseFinal(string fileNo, CancellationToken ct) => (await billing.RaiseFinalAsync(fileNo, ct)).ToDto();

    [HttpPost("files/{fileNo}/storage")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<InvoiceDto> RaiseStorage(string fileNo, CancellationToken ct) => (await billing.RaiseStorageAsync(fileNo, ct)).ToDto();

    [HttpGet("invoices")]
    public async Task<List<InvoiceDto>> Invoices([FromQuery] string? fileNo, CancellationToken ct)
    {
        var q = db.Invoices.AsNoTracking().Include(i => i.Client).AsQueryable();
        if (!string.IsNullOrWhiteSpace(fileNo)) q = q.Where(i => i.FileNo == fileNo);
        return (await q.OrderByDescending(i => i.IssuedOn).ThenByDescending(i => i.InvoiceNo).ToListAsync(ct)).Select(i => i.ToDto()).ToList();
    }

    /// <summary>Reimbursement register: costs paid on clients' behalf, with the file's client and vessel.</summary>
    [HttpGet("reimbursables")]
    public async Task<List<ReimbursableDto>> Reimbursables(CancellationToken ct) =>
        await (from r in db.Reimbursables.AsNoTracking()
               join f in db.Files on r.FileNo equals f.FileNo
               orderby r.PaidOn descending, r.Id descending
               select new ReimbursableDto(r.Id, r.FileNo, f.Client!.Name, f.Vessel!.Name, r.Description, r.Amount, r.PaidOn, r.InvoiceNo))
            .ToListAsync(ct);

    [HttpPost("reimbursables")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<ReimbursableDto> AddReimbursable(CreateReimbursableRequest request, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().Include(x => x.Client).Include(x => x.Vessel).SingleOrDefaultAsync(x => x.FileNo == request.FileNo, ct)
                ?? throw DomainException.NotFound($"File {request.FileNo}");
        var r = new ReimbursableCost
        {
            FileNo = request.FileNo, Description = request.Description.Trim(), Amount = Money.R2(request.Amount),
            PaidOn = request.PaidOn ?? clock.Today
        };
        db.Reimbursables.Add(r);
        await db.SaveChangesAsync(ct);
        return new ReimbursableDto(r.Id, r.FileNo, f.Client!.Name, f.Vessel!.Name, r.Description, r.Amount, r.PaidOn, r.InvoiceNo);
    }

    /// <summary>Records several costs paid for clients in one go; all lines are saved or none.</summary>
    [HttpPost("reimbursables/batch")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<List<ReimbursableDto>> AddReimbursables(ReimbursementBatchRequest request, CancellationToken ct)
    {
        var nos = request.Lines.Select(l => l.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().Include(x => x.Client).Include(x => x.Vessel).Where(x => nos.Contains(x.FileNo)).ToDictionaryAsync(x => x.FileNo, ct);
        var errors = new List<string>();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var l = request.Lines[i];
            if (!files.ContainsKey(l.FileNo)) errors.Add($"Line {i + 1}: unknown file {l.FileNo}");
            if (string.IsNullOrWhiteSpace(l.Description)) errors.Add($"Line {i + 1}: description is required");
            if (l.Amount <= 0) errors.Add($"Line {i + 1}: amount must be above zero");
        }
        if (errors.Count > 0) throw new DomainException(string.Join("\n", errors));

        var rows = request.Lines.Select(l => new ReimbursableCost
        {
            FileNo = l.FileNo, Description = l.Description.Trim(), Amount = Money.R2(l.Amount), PaidOn = l.PaidOn ?? clock.Today
        }).ToList();
        db.Reimbursables.AddRange(rows);
        await db.SaveChangesAsync(ct);
        return rows.Select(r => new ReimbursableDto(r.Id, r.FileNo, files[r.FileNo].Client!.Name, files[r.FileNo].Vessel!.Name, r.Description, r.Amount, r.PaidOn, r.InvoiceNo)).ToList();
    }

    [HttpPost("reimbursables/{id:int}/recharge")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<InvoiceDto> Recharge(int id, CancellationToken ct) => (await billing.RechargeAsync(id, ct)).ToDto();

    /// <summary>Journals behind each invoice, kept for the finance interface (no longer shown on the billing page).</summary>
    [HttpGet("journals")]
    public async Task<List<JournalDto>> Journals(CancellationToken ct) =>
        (await db.Journals.AsNoTracking().Include(j => j.Lines).OrderByDescending(j => j.PostedOn).ThenByDescending(j => j.Id).Take(200).ToListAsync(ct))
        .Select(j => j.ToDto()).ToList();
}
