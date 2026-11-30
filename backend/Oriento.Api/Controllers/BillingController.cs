using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>Handling and storage billing per file, reimbursable recharges, invoices and journals.</summary>
[Route("api/billing")]
[Authorize(Policy = Permissions.Staff)]
public class BillingController(AppDbContext db, BillingService billing, StockService stock, IClock clock) : ApiControllerBase
{
    [HttpGet("files")]
    public async Task<List<FileBillingDto>> Files(CancellationToken ct)
    {
        var files = await db.Files.AsNoTracking().Include(f => f.BillsOfLading).OrderBy(f => f.FileNo).ToListAsync(ct);
        var sums = await billing.GetSummariesAsync(files, ct);
        var pos = await stock.GetPositionsAsync(files.Select(f => f.FileNo).ToList(), ct);
        return files.Select(f =>
        {
            var s = sums[f.FileNo];
            var p = pos[f.FileNo];
            return new FileBillingDto(f.FileNo, f.Client, f.Product, f.Vessel, f.BillsOfLading.Select(b => b.ToDto()).ToList(),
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
        var q = db.Invoices.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(fileNo)) q = q.Where(i => i.FileNo == fileNo);
        return (await q.OrderByDescending(i => i.IssuedOn).ThenByDescending(i => i.InvoiceNo).ToListAsync(ct)).Select(i => i.ToDto()).ToList();
    }

    [HttpGet("reimbursables")]
    public async Task<List<ReimbursableDto>> Reimbursables(CancellationToken ct) =>
        (await db.Reimbursables.AsNoTracking().OrderBy(r => r.FileNo).ThenBy(r => r.Id).ToListAsync(ct)).Select(r => r.ToDto()).ToList();

    [HttpPost("reimbursables")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<ReimbursableDto> AddReimbursable(CreateReimbursableRequest request, CancellationToken ct)
    {
        if (!await db.Files.AnyAsync(f => f.FileNo == request.FileNo, ct)) throw DomainException.NotFound($"File {request.FileNo}");
        var r = new Domain.ReimbursableCost
        {
            FileNo = request.FileNo, Description = request.Description.Trim(), Amount = Money.R2(request.Amount),
            PaidOn = request.PaidOn ?? clock.Today
        };
        db.Reimbursables.Add(r);
        await db.SaveChangesAsync(ct);
        return r.ToDto();
    }

    [HttpPost("reimbursables/{id:int}/recharge")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<InvoiceDto> Recharge(int id, CancellationToken ct) => (await billing.RechargeAsync(id, ct)).ToDto();

    [HttpGet("journals")]
    public async Task<List<JournalDto>> Journals(CancellationToken ct) =>
        (await db.Journals.AsNoTracking().Include(j => j.Lines).OrderByDescending(j => j.PostedOn).ThenByDescending(j => j.Id).Take(200).ToListAsync(ct))
        .Select(j => j.ToDto()).ToList();
}
