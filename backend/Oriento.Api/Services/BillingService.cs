using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Services;

public record BillingSummary(
    string FileNo, FileTariff Tariff,
    Invoice? Advance, Invoice? Final,
    decimal AdvanceBasisMt, decimal AdvanceAmount,
    decimal ActualValue, decimal BalancePart, decimal TrueUp, decimal FinalAmount, bool FinalIsCreditNote,
    bool CanRaiseAdvance, bool CanRaiseFinal, string? FinalBlockedReason,
    decimal StorageAccrued, decimal StorageInvoiced, decimal StorageOutstanding, bool CanRaiseStorage,
    decimal HandlingInvoiced, bool HasTariff);

/// <summary>
/// Two-event handling billing (advance on manifest/discharge, balance on actual received with
/// true-up), storage billing from the daily accrual, recharges, and the journals behind each invoice.
/// Every amount uses the rates on the file's own tariff. Invoices are maker-checker: one user requests,
/// a different user approves, and only then is the invoice numbered and journalised.
/// </summary>
public class BillingService(AppDbContext db, IClock clock, NumberService numbers, StockService stock, TariffService tariffs)
{
    public const string AdvanceRevenue = "Handling revenue (advance billing)";
    public const string FinalRevenue = "Handling revenue (final billing)";
    public const string StorageRevenue = "Storage revenue";
    public const string ReimbursableClearing = "Reimbursable costs clearing";
    public static string Debtors(string client) => $"Trade debtors - {client}";

    public static BillingSummary Compute(CargoFile f, StockPosition pos, FileTariff t, IReadOnlyCollection<Invoice> invoices, bool hasTariff = true)
    {
        var r = t.HandlingRate;
        var p = t.AdvancePct / 100m;
        var adv = invoices.FirstOrDefault(i => i.Kind == InvoiceKind.Advance);
        var fin = invoices.FirstOrDefault(i => i.Kind is InvoiceKind.Final or InvoiceKind.CreditNote);

        var advBasis = t.AdvanceBasis == AdvanceBasis.Manifest ? f.ManifestMt : f.DischargedMt;
        var advAmt = adv?.Amount ?? Money.R2(advBasis * p * r);
        var actual = Money.R2(pos.ReceivedMt * r);
        var balance = Money.R2(pos.ReceivedMt * (1 - p) * r);
        var trueUp = t.TrueUp && adv is not null ? Money.R2(pos.ReceivedMt * p * r - advAmt) : 0;
        var finAmt = fin?.SignedAmount ?? balance + trueUp;

        string? blocked = fin is not null ? null
            : !hasTariff ? "Create the file's tariff first"
            : adv is null ? "Raise the advance invoice first"
            : !f.BaggingClosed ? "Waiting for bagging to close"
            : null;

        var storageInvoiced = invoices.Where(i => i.Kind == InvoiceKind.Storage).Sum(i => i.Amount);
        var storageOutstanding = Money.R2(Math.Max(0, pos.StorageAccrued - storageInvoiced));
        var handlingInvoiced = invoices.Where(i => i.Kind is InvoiceKind.Advance or InvoiceKind.Final or InvoiceKind.CreditNote).Sum(i => i.SignedAmount);

        return new BillingSummary(f.FileNo, t, adv, fin, adv?.BasisMt ?? advBasis, advAmt, actual, balance, trueUp, finAmt, finAmt < 0,
            hasTariff && adv is null && advBasis > 0, hasTariff && adv is not null && fin is null && f.BaggingClosed, blocked,
            pos.StorageAccrued, storageInvoiced, storageOutstanding, hasTariff && storageOutstanding >= 1m, handlingInvoiced, hasTariff);
    }

    public async Task<Dictionary<string, BillingSummary>> GetSummariesAsync(IReadOnlyCollection<CargoFile> files, CancellationToken ct = default)
    {
        var nos = files.Select(f => f.FileNo).ToList();
        var positions = await stock.GetPositionsAsync(nos, ct);
        var fileTariffs = await tariffs.ForFilesAsync(nos, ct);
        var withTariff = (await db.FileTariffs.AsNoTracking().Where(t => nos.Contains(t.FileNo)).Select(t => t.FileNo).ToListAsync(ct)).ToHashSet();
        var invoices = (await db.Invoices.AsNoTracking().Include(i => i.Client).Where(i => nos.Contains(i.FileNo)).ToListAsync(ct)).ToLookup(i => i.FileNo);
        return files.ToDictionary(f => f.FileNo,
            f => Compute(f, positions.GetValueOrDefault(f.FileNo) ?? StockPosition.Empty(f.FileNo), fileTariffs[f.FileNo], invoices[f.FileNo].ToList(), withTariff.Contains(f.FileNo)));
    }

    // ---------- maker-checker ----------

    public async Task<List<InvoiceRequestDto>> ListRequestsAsync(ApprovalStatus? status, CancellationToken ct = default)
    {
        var q = db.InvoiceRequests.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(r => r.Status == status);
        var rows = await q.OrderByDescending(r => r.RequestedAt).Take(200).ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    public async Task<List<InvoiceRequestDto>> ToDtosAsync(List<InvoiceRequest> rows, CancellationToken ct = default)
    {
        var nos = rows.Select(r => r.FileNo).Distinct().ToList();
        var clients = await db.Files.AsNoTracking().Where(f => nos.Contains(f.FileNo)).Select(f => new { f.FileNo, f.Client!.Name }).ToDictionaryAsync(x => x.FileNo, x => x.Name, ct);
        return rows.Select(r => new InvoiceRequestDto(r.Id, r.FileNo, clients.GetValueOrDefault(r.FileNo) ?? "", r.Kind, r.ReimbursableId, r.Description, r.Amount,
            r.Status, r.RequestedById, r.RequestedBy, r.RequestedAt, r.DecidedBy, r.DecidedAt, r.RejectReason, r.InvoiceNo)).ToList();
    }

    /// <summary>Asks for an advance, final or storage invoice on a file. Nothing is invoiced until another user approves.</summary>
    public async Task<InvoiceRequestDto> RequestAsync(string fileNo, InvoiceRequestKind kind, Actor by, CancellationToken ct = default)
    {
        if (kind == InvoiceRequestKind.Recharge) throw new DomainException("Recharges are requested from the reimbursement register.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = await LockFileAsync(fileNo, ct);
        await EnsureNoOpenRequestAsync(fileNo, kind, null, ct);
        var t = await tariffs.ForFileAsync(fileNo, ct);
        var pos = await stock.GetPositionAsync(fileNo, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.FileNo == fileNo).ToListAsync(ct);
        var s = Compute(f, pos, t, invoices);
        var (amount, description) = kind switch
        {
            InvoiceRequestKind.Advance => s.CanRaiseAdvance ? (s.AdvanceAmount, $"Handling advance {t.AdvancePct}% on {s.AdvanceBasisMt:N2} MT")
                : throw DomainException.Conflict(s.Advance is not null ? $"Advance {s.Advance.InvoiceNo} is already raised for {fileNo}." : $"{fileNo} has no quantity to bill yet."),
            InvoiceRequestKind.Final => s.CanRaiseFinal
                ? (s.FinalAmount, s.FinalIsCreditNote ? "Credit note: advance exceeded actual handling" : $"Handling balance {100 - t.AdvancePct}% on {pos.ReceivedMt:N2} MT received")
                : throw DomainException.Conflict(s.Final is not null ? $"Final billing {s.Final.InvoiceNo} is already raised for {fileNo}." : s.FinalBlockedReason ?? "Final invoice is not ready."),
            _ => s.CanRaiseStorage ? (s.StorageOutstanding, $"Storage to {clock.Today:dd MMM yyyy}") : throw DomainException.Conflict($"No storage outstanding on {fileNo}."),
        };
        var r = NewRequest(fileNo, kind, null, description, amount, by);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (await ToDtosAsync([r], ct))[0];
    }

    /// <summary>Asks to recharge a reimbursable cost to the client.</summary>
    public async Task<InvoiceRequestDto> RequestRechargeAsync(int reimbursableId, Actor by, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = (await db.Reimbursables.FromSqlInterpolated($"SELECT * FROM \"Reimbursables\" WHERE \"Id\" = {reimbursableId} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound("Reimbursable cost");
        if (c.InvoiceNo is not null) throw DomainException.Conflict($"Already recharged on {c.InvoiceNo}.");
        await EnsureNoOpenRequestAsync(c.FileNo, InvoiceRequestKind.Recharge, c.Id, ct);
        var r = NewRequest(c.FileNo, InvoiceRequestKind.Recharge, c.Id, $"Recharge: {c.Description}", c.Amount, by);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (await ToDtosAsync([r], ct))[0];
    }

    /// <summary>
    /// Approves a request: raises the invoice and its journal with the amount as at today. The approver must not be the
    /// requester. If the invoice can no longer be raised (e.g. already raised another way), nothing changes.
    /// </summary>
    public async Task<(InvoiceRequestDto Request, Invoice Invoice)> ApproveAsync(int id, Actor by, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var r = await LockRequestAsync(id, ct);
        if (r.RequestedById == by.Id)
            throw new DomainException("You requested this invoice, so another user must approve it.", StatusCodes.Status403Forbidden);
        var inv = r.Kind switch
        {
            InvoiceRequestKind.Advance => await RaiseAdvanceAsync(r.FileNo, ct),
            InvoiceRequestKind.Final => await RaiseFinalAsync(r.FileNo, ct),
            InvoiceRequestKind.Storage => await RaiseStorageAsync(r.FileNo, ct),
            _ => await RechargeAsync(r.ReimbursableId ?? throw new DomainException("The request has no cost line."), ct),
        };
        r.Status = ApprovalStatus.Approved;
        r.DecidedById = by.Id;
        r.DecidedBy = by.Name;
        r.DecidedAt = clock.Now;
        r.InvoiceNo = inv.InvoiceNo;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ((await ToDtosAsync([r], ct))[0], inv);
    }

    /// <summary>Rejects a request (an approver, with a reason) or withdraws it (the requester).</summary>
    public async Task<InvoiceRequestDto> RejectAsync(int id, string? reason, Actor by, bool mayApprove, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var r = await LockRequestAsync(id, ct);
        var own = r.RequestedById == by.Id;
        if (!own && !mayApprove) throw new DomainException("Your role cannot reject invoices requested by someone else.", StatusCodes.Status403Forbidden);
        if (!own && string.IsNullOrWhiteSpace(reason)) throw new DomainException("Enter a reason for rejecting.");
        r.Status = ApprovalStatus.Rejected;
        r.DecidedById = by.Id;
        r.DecidedBy = by.Name;
        r.DecidedAt = clock.Now;
        r.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Withdrawn by the requester" : reason.Trim();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (await ToDtosAsync([r], ct))[0];
    }

    private InvoiceRequest NewRequest(string fileNo, InvoiceRequestKind kind, int? reimbursableId, string description, decimal amount, Actor by)
    {
        var r = new InvoiceRequest
        {
            FileNo = fileNo, Kind = kind, ReimbursableId = reimbursableId, Description = description, Amount = Money.R2(amount),
            RequestedById = by.Id, RequestedBy = by.Name, RequestedAt = clock.Now
        };
        db.InvoiceRequests.Add(r);
        return r;
    }

    private async Task EnsureNoOpenRequestAsync(string fileNo, InvoiceRequestKind kind, int? reimbursableId, CancellationToken ct)
    {
        var open = await db.InvoiceRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.FileNo == fileNo && r.Kind == kind && r.ReimbursableId == reimbursableId && r.Status == ApprovalStatus.Pending, ct);
        if (open is not null) throw DomainException.Conflict($"{open.RequestedBy} already requested this invoice; it is waiting for approval.");
    }

    private async Task<InvoiceRequest> LockRequestAsync(int id, CancellationToken ct)
    {
        var r = (await db.InvoiceRequests.FromSqlInterpolated($"SELECT * FROM \"InvoiceRequests\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound("Invoice request");
        if (r.Status != ApprovalStatus.Pending) throw DomainException.Conflict($"This invoice request was already {r.Status.ToString().ToLowerInvariant()} by {r.DecidedBy}.");
        return r;
    }

    private async Task<CargoFile> LockFileAsync(string fileNo, CancellationToken ct) =>
        (await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = {fileNo} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
        ?? throw DomainException.NotFound($"File {fileNo}");

    // ---------- posting (runs inside the approval's transaction) ----------

    private async Task<Invoice> RaiseAdvanceAsync(string fileNo, CancellationToken ct = default) =>
        await WithLockedFileAsync(fileNo, async (f, s, client) =>
        {
            if (!s.CanRaiseAdvance)
                throw DomainException.Conflict(s.Advance is not null ? $"Advance {s.Advance.InvoiceNo} is already raised for {fileNo}." : $"{fileNo} has no quantity to bill yet.");
            var basis = s.Tariff.AdvanceBasis == AdvanceBasis.Manifest ? "manifested" : "discharged";
            return await PostInvoiceAsync(f, client, InvoiceKind.Advance, $"Handling advance {s.Tariff.AdvancePct}% on {basis} quantity at USD {s.Tariff.HandlingRate:0.00##}/MT",
                s.AdvanceBasisMt, s.AdvanceAmount, Debtors(client.Name), AdvanceRevenue, ct);
        }, ct);

    private async Task<Invoice> RaiseFinalAsync(string fileNo, CancellationToken ct = default) =>
        await WithLockedFileAsync(fileNo, async (f, s, client) =>
        {
            if (!s.CanRaiseFinal)
                throw DomainException.Conflict(s.Final is not null ? $"Final billing {s.Final.InvoiceNo} is already raised for {fileNo}." : s.FinalBlockedReason ?? "Final invoice is not ready.");
            var pos = await stock.GetPositionAsync(fileNo, ct);
            if (s.FinalAmount < 0)
                // Received far below the advance basis: the client was over-billed, so credit the difference.
                return await PostInvoiceAsync(f, client, InvoiceKind.CreditNote, "Credit note: advance exceeded actual handling",
                    pos.ReceivedMt, -s.FinalAmount, FinalRevenue, Debtors(client.Name), ct);
            return await PostInvoiceAsync(f, client, InvoiceKind.Final,
                $"Handling balance {100 - s.Tariff.AdvancePct}% on actual received at USD {s.Tariff.HandlingRate:0.00##}/MT" + (s.TrueUp != 0 ? " with advance true-up" : ""),
                pos.ReceivedMt, s.FinalAmount, Debtors(client.Name), FinalRevenue, ct);
        }, ct);

    private async Task<Invoice> RaiseStorageAsync(string fileNo, CancellationToken ct = default) =>
        await WithLockedFileAsync(fileNo, async (f, s, client) =>
        {
            if (!s.CanRaiseStorage) throw DomainException.Conflict($"No storage outstanding on {fileNo}.");
            return await PostInvoiceAsync(f, client, InvoiceKind.Storage,
                $"Storage to {clock.Today:dd MMM yyyy} at USD {s.Tariff.StorageRate:0.00##}/MT/day after {s.Tariff.FreeDays} free days",
                0, s.StorageOutstanding, Debtors(client.Name), StorageRevenue, ct);
        }, ct);

    private async Task<Invoice> RechargeAsync(int reimbursableId, CancellationToken ct = default)
    {
        var r = (await db.Reimbursables.FromSqlInterpolated($"SELECT * FROM \"Reimbursables\" WHERE \"Id\" = {reimbursableId} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound("Reimbursable cost");
        if (r.InvoiceNo is not null) throw DomainException.Conflict($"Already recharged on {r.InvoiceNo}.");
        var f = await db.Files.Include(x => x.Client).SingleAsync(x => x.FileNo == r.FileNo, ct);
        var inv = await PostInvoiceAsync(f, f.Client!, InvoiceKind.Reimbursement, r.Description, 0, r.Amount, Debtors(f.Client!.Name), ReimbursableClearing, ct);
        r.InvoiceNo = inv.InvoiceNo;
        await db.SaveChangesAsync(ct);
        return inv;
    }

    private async Task<Invoice> WithLockedFileAsync(string fileNo, Func<CargoFile, BillingSummary, Client, Task<Invoice>> action, CancellationToken ct)
    {
        var f = await LockFileAsync(fileNo, ct);
        var client = await db.Clients.SingleAsync(c => c.Id == f.ClientId, ct);
        var t = await tariffs.ForFileAsync(fileNo, ct);
        var pos = await stock.GetPositionAsync(fileNo, ct);
        var invoices = await db.Invoices.Where(i => i.FileNo == fileNo).ToListAsync(ct);
        var inv = await action(f, Compute(f, pos, t, invoices), client);
        await db.SaveChangesAsync(ct);
        return inv;
    }

    private async Task<Invoice> PostInvoiceAsync(CargoFile f, Client client, InvoiceKind kind, string description, decimal basisMt, decimal amount,
        string debitAccount, string creditAccount, CancellationToken ct)
    {
        var no = await numbers.NextInvoiceNoAsync(ct);
        var inv = new Invoice
        {
            InvoiceNo = no, FileNo = f.FileNo, Kind = kind, Description = description, BasisMt = basisMt,
            Amount = Money.R2(amount), IssuedOn = clock.Today, ClientId = client.Id, Client = client
        };
        db.Invoices.Add(inv);
        db.Journals.Add(new JournalEntry
        {
            PostedOn = clock.Today, Reference = no, Narration = $"{description} · {f.FileNo}",
            Lines = [new() { Side = JournalSide.Dr, Account = debitAccount, Amount = inv.Amount },
                     new() { Side = JournalSide.Cr, Account = creditAccount, Amount = inv.Amount }]
        });
        return inv;
    }
}
