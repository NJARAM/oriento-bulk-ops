using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;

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
/// Every amount uses the rates on the file's own tariff.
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

    public async Task<Invoice> RaiseAdvanceAsync(string fileNo, CancellationToken ct = default) =>
        await WithLockedFileAsync(fileNo, async (f, s, client) =>
        {
            if (!s.CanRaiseAdvance)
                throw DomainException.Conflict(s.Advance is not null ? $"Advance {s.Advance.InvoiceNo} is already raised for {fileNo}." : $"{fileNo} has no quantity to bill yet.");
            var basis = s.Tariff.AdvanceBasis == AdvanceBasis.Manifest ? "manifested" : "discharged";
            return await PostInvoiceAsync(f, client, InvoiceKind.Advance, $"Handling advance {s.Tariff.AdvancePct}% on {basis} quantity at USD {s.Tariff.HandlingRate:0.00##}/MT",
                s.AdvanceBasisMt, s.AdvanceAmount, Debtors(client.Name), AdvanceRevenue, ct);
        }, ct);

    public async Task<Invoice> RaiseFinalAsync(string fileNo, CancellationToken ct = default) =>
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

    public async Task<Invoice> RaiseStorageAsync(string fileNo, CancellationToken ct = default) =>
        await WithLockedFileAsync(fileNo, async (f, s, client) =>
        {
            if (!s.CanRaiseStorage) throw DomainException.Conflict($"No storage outstanding on {fileNo}.");
            return await PostInvoiceAsync(f, client, InvoiceKind.Storage,
                $"Storage to {clock.Today:dd MMM yyyy} at USD {s.Tariff.StorageRate:0.00##}/MT/day after {s.Tariff.FreeDays} free days",
                0, s.StorageOutstanding, Debtors(client.Name), StorageRevenue, ct);
        }, ct);

    public async Task<Invoice> RechargeAsync(int reimbursableId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var r = (await db.Reimbursables.FromSqlInterpolated($"SELECT * FROM \"Reimbursables\" WHERE \"Id\" = {reimbursableId} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound("Reimbursable cost");
        if (r.InvoiceNo is not null) throw DomainException.Conflict($"Already recharged on {r.InvoiceNo}.");
        var f = await db.Files.Include(x => x.Client).SingleAsync(x => x.FileNo == r.FileNo, ct);
        var inv = await PostInvoiceAsync(f, f.Client!, InvoiceKind.Reimbursement, r.Description, 0, r.Amount, Debtors(f.Client!.Name), ReimbursableClearing, ct);
        r.InvoiceNo = inv.InvoiceNo;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return inv;
    }

    private async Task<Invoice> WithLockedFileAsync(string fileNo, Func<CargoFile, BillingSummary, Client, Task<Invoice>> action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var f = (await db.Files.FromSqlInterpolated($"SELECT * FROM \"Files\" WHERE \"FileNo\" = {fileNo} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                ?? throw DomainException.NotFound($"File {fileNo}");
        var client = await db.Clients.SingleAsync(c => c.Id == f.ClientId, ct);
        var t = await tariffs.ForFileAsync(fileNo, ct);
        var pos = await stock.GetPositionAsync(fileNo, ct);
        var invoices = await db.Invoices.Where(i => i.FileNo == fileNo).ToListAsync(ct);
        var inv = await action(f, Compute(f, pos, t, invoices), client);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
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
