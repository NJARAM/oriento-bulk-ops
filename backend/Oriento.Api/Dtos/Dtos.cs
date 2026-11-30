using System.ComponentModel.DataAnnotations;
using Oriento.Api.Domain;

namespace Oriento.Api.Dtos;

// ---------- files & documentation ----------
public record BillOfLadingDto(string BlNo, string Consignee, decimal QuantityMt);

public record ReleaseOrderDto(string ReleaseOrderNo, string FileNo, int AuthorisedBags, int ReleasedBags, int RemainingBags, DateOnly IssuedOn, string? Destination);

public record CargoFileDto(
    string FileNo, string Vessel, string Voyage, DateOnly Eta, string Client, string Product,
    decimal ManifestMt, decimal DischargedMt, decimal ReceivedMt, bool DischargeDone, bool BaggingClosed,
    DateOnly? FirstReceiptOn, string Status, bool HasInvoices, bool ManifestLocked,
    List<BillOfLadingDto> BillsOfLading);

public record SaveFileRequest(
    [Required, MaxLength(120)] string Vessel,
    [Required, MaxLength(40)] string Voyage,
    DateOnly Eta,
    [Required, MaxLength(160)] string Client,
    [Required, MaxLength(120)] string Product,
    [Required, MinLength(1)] List<BillOfLadingDto> BillsOfLading);

public record SaveFileResult(CargoFileDto File, string? Warning);

public record CreateReleaseOrderRequest([Range(1, 10_000_000)] int AuthorisedBags, string? Destination, string? ReleaseOrderNo);

public record DocumentDto(int Id, string FileNo, string? BlNo, string Type, string FileName, bool HasContent, long SizeBytes, DateTimeOffset UploadedAt);

// ---------- weighbridge ----------
/// <summary>Payload the weighbridge system posts for each completed weighing.</summary>
public record TicketIngestRequest(
    [Required] string TicketNo, [Required] string ApiRef, [Required] string Direction,
    [Required] string Vehicle, string Driver, [Required] string FileNo,
    string? ReleaseOrder, int? Bags, [Range(1, 200_000)] int GrossKg, [Range(1, 200_000)] int TareKg,
    DateTimeOffset? WeighedAt);

public record TicketDto(
    string TicketNo, string ApiRef, TicketDirection Direction, string Truck, string Driver,
    string FileNo, string Client, List<string> BlNos, string? ReleaseOrderNo, int? Bags,
    decimal GrossT, decimal TareT, decimal NetMt, decimal? ExpectedMt, decimal? VariancePct, bool NeedsVarianceApproval,
    DateTimeOffset WeighedAt, TicketStatus Status, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    string? RejectReason, bool VarianceApproved, string? VarianceApprovedBy);

public record TicketSummaryDto(int PendingIn, int PendingOut, int ConfirmedToday, DateTimeOffset? LastTicketAt, decimal TolerancePct);

public record ConfirmTicketsRequest([Required, MinLength(1)] List<string> TicketNos);
public record ConfirmResult(int Confirmed, decimal ReceivedMt, int BagsDispatched);
public record RejectTicketRequest([Required] string Reason);

// ---------- stock ----------
public record StockRowDto(
    string FileNo, string Client, string Product, string Vessel,
    decimal ReceivedMt, decimal BulkOnHandMt, int BagsMade, int BagsOnHand, decimal DispatchedMt, decimal LossMt,
    int TornBags, int RebaggedBags, decimal OnHandMt, bool BaggingClosed, bool Reconciles, decimal ReconDiffMt,
    int DaysInStore, int ChargeableDays, decimal StorageAccrued);

public record BaggingRequest([Required] string FileNo, [Range(0.001, 100_000)] decimal BulkMt, [Range(1, 10_000_000)] int Bags);
public record RebaggingRequest([Required] string FileNo, [Range(1, 10_000_000)] int TornBags, [Range(0, 10_000_000)] int RebaggedBags);

public record MovementDto(long Id, string FileNo, DateOnly OccurredOn, MovementKind Kind, string Reference, string? ReleaseOrderNo,
    decimal ReceivedMt, decimal BulkToBagMt, int BagsMade, decimal LossMt, int TornBags, int RebaggedBags, decimal BulkOutMt, int BagsOut, string RecordedBy);

// ---------- billing ----------
public record InvoiceDto(string InvoiceNo, string FileNo, InvoiceKind Kind, string Description, decimal BasisMt, decimal Amount, decimal SignedAmount, DateOnly IssuedOn, string Client);

public record FileBillingDto(
    string FileNo, string Client, string Product, string Vessel, List<BillOfLadingDto> BillsOfLading,
    decimal ReceivedMt, bool BaggingClosed,
    InvoiceDto? Advance, InvoiceDto? Final,
    decimal AdvanceBasisMt, decimal AdvanceAmount, bool CanRaiseAdvance,
    decimal BalancePart, decimal TrueUp, decimal FinalAmount, bool FinalIsCreditNote, bool CanRaiseFinal, string? FinalBlockedReason,
    decimal ActualValue,
    decimal StorageAccrued, decimal StorageInvoiced, decimal StorageOutstanding, int ChargeableDays, bool CanRaiseStorage);

public record ReimbursableDto(int Id, string FileNo, string Description, decimal Amount, DateOnly PaidOn, string? InvoiceNo);
public record CreateReimbursableRequest([Required] string FileNo, [Required, MaxLength(200)] string Description, [Range(0.01, 10_000_000)] decimal Amount, DateOnly? PaidOn);

public record JournalLineDto(JournalSide Side, string Account, decimal Amount);
public record JournalDto(int Id, DateOnly PostedOn, string Reference, string Narration, List<JournalLineDto> Lines);

// ---------- vessel P&L ----------
public record PnlLineDto(string Label, decimal Amount, string Basis);
public record PnlFileDto(string FileNo, string Product);
public record VesselCostDto(int Id, string Vessel, string Category, string Description, decimal Amount, DateOnly PostedOn);

public record VesselPnlDto(
    string Vessel, string Clients, List<PnlFileDto> Files, decimal ReceivedMt,
    List<PnlLineDto> Revenue, List<PnlLineDto> Costs,
    decimal TotalRevenue, decimal TotalCost, decimal GrossProfit, decimal MarginPct, decimal GrossProfitPerMt,
    decimal ReimbursablesPaid, decimal ReimbursablesRecharged,
    List<VesselCostDto> CostEntries);

public record PnlOverviewDto(decimal TotalRevenue, decimal TotalCost, decimal GrossProfit, decimal MarginPct, List<VesselPnlDto> Vessels, string[] Categories);

public record CreateVesselCostRequest([Required] string Vessel, [Required] string Category, [MaxLength(200)] string? Description, [Range(0.01, 10_000_000)] decimal Amount);

// ---------- dashboard & portal ----------
public record AlertDto(string Level, string Message);

public record FileProgressDto(string FileNo, string Vessel, string Client, string Product, decimal ManifestMt, decimal ReceivedMt,
    decimal DispatchedMt, decimal BaggedOnHandMt, decimal BulkOnHandMt);

public record DashboardDto(
    DateOnly Today, decimal DischargedMt, decimal ManifestMt, decimal BulkOnHandMt, int BagsOnHand, int BagKg,
    decimal BillingReady, List<FileProgressDto> Progress, List<AlertDto> Alerts, List<TicketDto> LatestTickets);

public record MilestoneDto(string Label, string State);

public record PortalFileDto(
    string FileNo, string Product, string Vessel, List<string> BlNos, List<MilestoneDto> Milestones,
    decimal ManifestMt, decimal ReceivedMt, int BagsOnHand, decimal BulkOnHandMt, decimal DispatchedMt,
    decimal StorageAccrued, List<InvoiceDto> Invoices, List<DocumentDto> Documents);

public record PortalDto(string Client, List<PortalFileDto> Files);

// ---------- tariffs ----------
public record TariffDto(
    [Range(0.01, 1000)] decimal HandlingRate,
    [Range(1, 99)] int AdvancePct,
    AdvanceBasis AdvanceBasis,
    bool TrueUp,
    [Range(0, 100)] decimal StorageRate,
    [Range(0, 365)] int FreeDays,
    [Range(1, 2000)] int BagKg,
    [Range(0, 100)] decimal TolerancePct,
    [Range(0, 1000)] decimal DischargeLabourPerMt,
    [Range(0, 1000)] decimal BaggingLabourPerBag,
    [Range(0, 1000)] decimal RebaggingLabourPerBag);

// ---------- lookups ----------
public record LookupsDto(string[] DocumentTypes, string[] CostCategories, string[] Clients, string[] Vessels);
