using Oriento.Api.Domain;
using Oriento.Api.Services;

namespace Oriento.Api.Dtos;

public static class Mapping
{
    public static InvoiceDto ToDto(this Invoice i) =>
        new(i.InvoiceNo, i.FileNo, i.Kind, i.Description, i.BasisMt, i.Amount, i.SignedAmount, i.IssuedOn, i.Client);

    public static DocumentDto ToDto(this CargoDocument d) =>
        new(d.Id, d.FileNo, d.BlNo, d.Type, d.FileName, d.StoredName != null, d.SizeBytes, d.UploadedAt);

    public static JournalDto ToDto(this JournalEntry j) =>
        new(j.Id, j.PostedOn, j.Reference, j.Narration, j.Lines.OrderBy(l => l.Side).Select(l => new JournalLineDto(l.Side, l.Account, l.Amount)).ToList());

    public static ReimbursableDto ToDto(this ReimbursableCost r) =>
        new(r.Id, r.FileNo, r.Description, r.Amount, r.PaidOn, r.InvoiceNo);

    public static BillOfLadingDto ToDto(this BillOfLading b) => new(b.BlNo, b.Consignee, b.QuantityMt);

    public static MovementDto ToDto(this StockMovement m) =>
        new(m.Id, m.FileNo, m.OccurredOn, m.Kind, m.Reference, m.ReleaseOrderNo, m.ReceivedMt, m.BulkToBagMt, m.BagsMade,
            m.LossMt, m.TornBags, m.RebaggedBags, m.BulkOutMt, m.BagsOut, m.RecordedBy);

    public static TicketDto ToDto(this WeighbridgeTicket t, CargoFile? file, Tariff tariff)
    {
        var isOut = t.Direction == TicketDirection.Out;
        return new TicketDto(
            t.TicketNo, t.ApiRef, t.Direction, t.Truck, t.Driver, t.FileNo, file?.Client ?? "",
            file?.BillsOfLading.Select(b => b.BlNo).ToList() ?? [], t.ReleaseOrderNo, t.Bags,
            t.GrossT, t.TareT, t.NetMt,
            isOut ? WeighbridgeService.ExpectedMt(t, tariff) : null,
            isOut ? WeighbridgeService.VariancePct(t, tariff) : null,
            t.Status == TicketStatus.Pending && WeighbridgeService.NeedsVarianceApproval(t, tariff),
            t.WeighedAt, t.Status, t.ConfirmedBy, t.ConfirmedAt, t.RejectReason, t.VarianceApproved, t.VarianceApprovedBy);
    }

    public static string StatusLabel(this CargoFile f, decimal receivedMt) =>
        f.BaggingClosed ? "Bagging closed" : receivedMt > 0 ? "Receiving" : "Awaiting vessel";
}
