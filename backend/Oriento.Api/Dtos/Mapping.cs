using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;
using Oriento.Api.Services;

namespace Oriento.Api.Dtos;

public static class Mapping
{
    /// <summary>Files with everything the screens show: client, product, vessel, BLs and the file's tariff.</summary>
    public static IQueryable<CargoFile> WithDetails(this IQueryable<CargoFile> q) =>
        q.Include(f => f.Client).Include(f => f.Product).Include(f => f.Vessel).Include(f => f.BillsOfLading).Include(f => f.Tariff);

    public static InvoiceDto ToDto(this Invoice i) =>
        new(i.InvoiceNo, i.FileNo, i.Kind, i.Description, i.BasisMt, i.Amount, i.SignedAmount, i.IssuedOn, i.ClientId, i.Client?.Name ?? "");

    public static DocumentDto ToDto(this CargoDocument d) =>
        new(d.Id, d.FileNo, d.BlNo, d.DocumentTypeId, d.DocumentType?.Name ?? "", d.FileName, d.StoredName != null, d.SizeBytes, d.UploadedAt);

    public static JournalDto ToDto(this JournalEntry j) =>
        new(j.Id, j.PostedOn, j.Reference, j.Narration, j.Lines.OrderBy(l => l.Side).Select(l => new JournalLineDto(l.Side, l.Account, l.Amount)).ToList());

    public static BillOfLadingDto ToDto(this BillOfLading b) => new(b.BlNo, b.QuantityMt);

    public static MovementDto ToDto(this StockMovement m) =>
        new(m.Id, m.FileNo, m.OccurredOn, m.Kind, m.Reference, m.BagSize?.Name, m.Shift, m.ReceivedMt, m.BulkToBagMt, m.BagsMade,
            m.LossMt, m.TornBags, m.RebaggedBags, m.BulkOutMt, m.BagsOut, m.RecordedBy);

    /// <summary>Needs the ticket's <c>BagSize</c> and the file loaded with <see cref="WithDetails"/>.</summary>
    public static TicketDto ToDto(this WeighbridgeTicket t, CargoFile? file)
    {
        var isOut = t.Direction == TicketDirection.Out;
        var tol = file?.Tariff?.TolerancePct ?? 0.5m;
        return new TicketDto(
            t.TicketNo, t.ApiRef, t.Direction, t.Truck, t.Driver, t.FileNo,
            file?.Client?.Name ?? "", file?.VesselId ?? 0, file?.Vessel?.Name ?? "",
            file?.BillsOfLading.Select(b => b.BlNo).ToList() ?? [],
            t.Bags, t.BagSizeId, t.BagSize?.Name,
            t.GrossT, t.TareT, t.NetMt,
            isOut ? WeighbridgeService.ExpectedMt(t) : null,
            isOut ? WeighbridgeService.VariancePct(t) : null,
            tol,
            t.Status == TicketStatus.Pending && WeighbridgeService.NeedsVarianceApproval(t, tol),
            t.WeighedAt, t.Status, t.ConfirmedBy, t.ConfirmedAt, t.RejectReason, t.VarianceApproved, t.VarianceApprovedBy, t.IsDemo);
    }

    public static string StatusLabel(this CargoFile f, decimal receivedMt) =>
        f.BaggingClosed ? "Bagging closed" : receivedMt > 0 ? "Receiving" : "Awaiting vessel";
}
