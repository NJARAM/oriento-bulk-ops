using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;
using Oriento.Api.Services;

namespace Oriento.Api.Controllers;

/// <summary>
/// Handling and storage billing per file (at the file's own rates), reimbursable recharges, invoices and journals.
/// Raising an invoice is maker-checker: the raise endpoints create a request, and a different user approves it.
/// </summary>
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
        var pending = (await billing.ToDtosAsync(await db.InvoiceRequests.AsNoTracking()
            .Where(r => r.Status == ApprovalStatus.Pending && r.Kind != InvoiceRequestKind.Recharge).OrderBy(r => r.RequestedAt).ToListAsync(ct), ct))
            .ToLookup(r => r.FileNo);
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
                s.ActualValue, s.StorageAccrued, s.StorageInvoiced, s.StorageOutstanding, p.ChargeableDays, s.CanRaiseStorage,
                f.Destination, pending[f.FileNo].ToList());
        }).ToList();
    }

    /// <summary>Requests the advance invoice. It is raised when another user approves the request.</summary>
    [HttpPost("files/{fileNo}/advance")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public Task<InvoiceRequestDto> RaiseAdvance(string fileNo, CancellationToken ct) => billing.RequestAsync(fileNo, InvoiceRequestKind.Advance, Actor, ct);

    /// <summary>Requests the final invoice (a credit note when the advance exceeded actual handling).</summary>
    [HttpPost("files/{fileNo}/final")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public Task<InvoiceRequestDto> RaiseFinal(string fileNo, CancellationToken ct) => billing.RequestAsync(fileNo, InvoiceRequestKind.Final, Actor, ct);

    [HttpPost("files/{fileNo}/storage")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public Task<InvoiceRequestDto> RaiseStorage(string fileNo, CancellationToken ct) => billing.RequestAsync(fileNo, InvoiceRequestKind.Storage, Actor, ct);

    /// <summary>Invoice requests, newest first (filter by status, e.g. Pending).</summary>
    [HttpGet("requests")]
    public Task<List<InvoiceRequestDto>> Requests([FromQuery] ApprovalStatus? status, CancellationToken ct) => billing.ListRequestsAsync(status, ct);

    /// <summary>Approves a request and raises the invoice. The approver must not be the requester.</summary>
    [HttpPost("requests/{id:int}/approve")]
    [Authorize(Policy = Permissions.ApproveInvoices)]
    public async Task<InvoiceDto> ApproveRequest(int id, CancellationToken ct) => (await billing.ApproveAsync(id, Actor, ct)).Invoice.ToDto();

    /// <summary>Rejects a request (approvers, with a reason) or withdraws it (the requester).</summary>
    [HttpPost("requests/{id:int}/reject")]
    public Task<InvoiceRequestDto> RejectRequest(int id, DecisionRequest request, CancellationToken ct) =>
        billing.RejectAsync(id, request.Reason, Actor, User.Can(Permissions.ApproveInvoices), ct);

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
               select new ReimbursableDto(r.Id, r.FileNo, f.Client!.Name, f.Vessel!.Name, r.PortChargeId, r.PortCharge!.Name, r.Description, r.Amount, r.PaidOn, r.InvoiceNo,
                   db.InvoiceRequests.Where(q => q.ReimbursableId == r.Id && q.Status == ApprovalStatus.Pending).Select(q => (int?)q.Id).FirstOrDefault()))
            .ToListAsync(ct);

    [HttpPost("reimbursables")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<ReimbursableDto> AddReimbursable(CreateReimbursableRequest request, CancellationToken ct) =>
        (await AddReimbursables(new ReimbursementBatchRequest([request]), ct))[0];

    /// <summary>Records several costs paid for clients in one go; all lines are saved or none.</summary>
    [HttpPost("reimbursables/batch")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public async Task<List<ReimbursableDto>> AddReimbursables(ReimbursementBatchRequest request, CancellationToken ct)
    {
        var nos = request.Lines.Select(l => l.FileNo).Distinct().ToList();
        var files = await db.Files.AsNoTracking().Include(x => x.Client).Include(x => x.Vessel).Where(x => nos.Contains(x.FileNo)).ToDictionaryAsync(x => x.FileNo, ct);
        var charges = await db.PortCharges.AsNoTracking().ToDictionaryAsync(x => x.Id, ct);
        var errors = new List<string>();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var l = request.Lines[i];
            if (!files.ContainsKey(l.FileNo)) errors.Add($"Line {i + 1}: unknown file {l.FileNo}");
            if (l.PortChargeId is int pc && (!charges.TryGetValue(pc, out var c) || !c.IsActive)) errors.Add($"Line {i + 1}: choose an active port charge");
            if (l.PortChargeId is null && string.IsNullOrWhiteSpace(l.Description)) errors.Add($"Line {i + 1}: choose the port charge");
            if (l.Amount <= 0) errors.Add($"Line {i + 1}: amount must be above zero");
        }
        if (errors.Count > 0) throw new DomainException(string.Join("\n", errors));

        // The description is the charge name, plus any note typed on the line.
        static string Describe(PortCharge? c, string? note) =>
            c is null ? note!.Trim() : string.IsNullOrWhiteSpace(note) ? c.Name : $"{c.Name}: {note.Trim()}";
        var rows = request.Lines.Select(l =>
        {
            var c = l.PortChargeId is int id ? charges[id] : null;
            return new ReimbursableCost
            {
                FileNo = l.FileNo, PortChargeId = c?.Id, Description = Describe(c, l.Description), Amount = Money.R2(l.Amount), PaidOn = l.PaidOn ?? clock.Today
            };
        }).ToList();
        db.Reimbursables.AddRange(rows);
        await db.SaveChangesAsync(ct);
        return rows.Select(r => new ReimbursableDto(r.Id, r.FileNo, files[r.FileNo].Client!.Name, files[r.FileNo].Vessel!.Name,
            r.PortChargeId, r.PortChargeId is int id ? charges[id].Name : null, r.Description, r.Amount, r.PaidOn, r.InvoiceNo, null)).ToList();
    }

    /// <summary>Requests a recharge invoice for a cost line. It is raised when another user approves the request.</summary>
    [HttpPost("reimbursables/{id:int}/recharge")]
    [Authorize(Policy = Permissions.ManageBilling)]
    public Task<InvoiceRequestDto> Recharge(int id, CancellationToken ct) => billing.RequestRechargeAsync(id, Actor, ct);

    /// <summary>Journals behind each invoice, kept for the finance interface (no longer shown on the billing page).</summary>
    [HttpGet("journals")]
    public async Task<List<JournalDto>> Journals(CancellationToken ct) =>
        (await db.Journals.AsNoTracking().Include(j => j.Lines).OrderByDescending(j => j.PostedOn).ThenByDescending(j => j.Id).Take(200).ToListAsync(ct))
        .Select(j => j.ToDto()).ToList();
}
