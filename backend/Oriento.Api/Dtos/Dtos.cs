using System.ComponentModel.DataAnnotations;
using Oriento.Api.Domain;

namespace Oriento.Api.Dtos;

// ---------- master data ----------
public record OptionDto(int Id, string Name);
public record BagSizeOptionDto(int Id, string Name, int Kg);

public record ClientDto(int Id, string Name, string? Code, string? ContactPerson, string? Phone, string? Email,
    string? Address, string? TaxNumber, bool IsActive, bool InUse);
public record SaveClientRequest(
    [Required, MaxLength(160)] string Name, [MaxLength(20)] string? Code, [MaxLength(120)] string? ContactPerson,
    [MaxLength(40)] string? Phone, [MaxLength(160), EmailAddress] string? Email, [MaxLength(300)] string? Address,
    [MaxLength(40)] string? TaxNumber, bool IsActive = true);

public record ProductDto(int Id, string Name, string? Description, bool IsActive, bool InUse);
public record SaveProductRequest([Required, MaxLength(120)] string Name, [MaxLength(300)] string? Description, bool IsActive = true);

public record VesselDto(int Id, string Name, string? ImoNumber, bool IsActive, bool InUse);
public record SaveVesselRequest([Required, MaxLength(120)] string Name, [MaxLength(20)] string? ImoNumber, bool IsActive = true);

public record BagSizeDto(int Id, string Name, int Kg, bool IsActive, bool InUse);
public record SaveBagSizeRequest([Required, MaxLength(40)] string Name, [Range(1, 5000)] int Kg, bool IsActive = true);

public record NamedItemDto(int Id, string Name, bool IsActive, bool InUse);
public record SaveNamedItemRequest([Required, MaxLength(80)] string Name, bool IsActive = true);

public record LookupsDto(
    List<OptionDto> Clients, List<OptionDto> Products, List<OptionDto> Vessels,
    List<OptionDto> CostCategories, List<BagSizeOptionDto> BagSizes, List<OptionDto> DocumentTypes,
    List<OptionDto> PortCharges, List<string> Destinations);

// ---------- files & documentation ----------
public record BillOfLadingDto([Required, MaxLength(60)] string BlNo, decimal QuantityMt);

public record CargoFileDto(
    string FileNo, int VesselId, string Vessel, string Voyage, DateOnly Eta,
    int ClientId, string Client, int ProductId, string Product, string? Destination,
    decimal ManifestMt, decimal DischargedMt, decimal ReceivedMt, bool DischargeDone, bool BaggingClosed,
    DateOnly? FirstReceiptOn, string Status, bool HasInvoices, bool ManifestLocked,
    List<BillOfLadingDto> BillsOfLading);

/// <summary>Vessel is given by name: an existing vessel is reused, a new name adds it to the vessel list.</summary>
public record SaveFileRequest(
    [Required, MaxLength(120)] string Vessel,
    [Required, MaxLength(40)] string Voyage,
    DateOnly Eta,
    [Range(1, int.MaxValue, ErrorMessage = "Choose a client")] int ClientId,
    [Range(1, int.MaxValue, ErrorMessage = "Choose a product")] int ProductId,
    [Required, MinLength(1)] List<BillOfLadingDto> BillsOfLading,
    [MaxLength(120)] string? Destination = null);

public record SaveFileResult(CargoFileDto File, string? Warning);

public record DocumentDto(int Id, string FileNo, string? BlNo, int DocumentTypeId, string Type, string FileName, bool HasContent, long SizeBytes, DateTimeOffset UploadedAt);

// ---------- weighbridge ----------
/// <summary>Payload the weighbridge system posts for each completed weighing.</summary>
public record TicketIngestRequest(
    [Required] string TicketNo, [Required] string ApiRef, [Required] string Direction,
    [Required] string Vehicle, string Driver, [Required] string FileNo,
    int? Bags, int? BagSizeKg, [Range(1, 200_000)] int GrossKg, [Range(1, 200_000)] int TareKg,
    DateTimeOffset? WeighedAt);

public record TicketDto(
    string TicketNo, string ApiRef, TicketDirection Direction, string Truck, string Driver,
    string FileNo, string Client, int VesselId, string Vessel, List<string> BlNos,
    int? Bags, int? BagSizeId, string? BagSize,
    decimal GrossT, decimal TareT, decimal NetMt, decimal? ExpectedMt, decimal? VariancePct, decimal TolerancePct, bool OutsideTolerance,
    DateTimeOffset WeighedAt, TicketStatus Status, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    string? RejectReason, bool VarianceApproved, string? VarianceApprovedBy, bool IsDemo);

public record TicketSummaryDto(int PendingIn, int PendingOut, int ConfirmedToday, DateTimeOffset? LastTicketAt, bool DemoTicketsEnabled, int PendingDemo);
public record DemoSettingsRequest(bool Enabled);

/// <summary>Tickets are confirmed per vessel: every ticket must belong to a file on that vessel.</summary>
public record ConfirmTicketsRequest([Required, MinLength(1)] List<string> TicketNos, [Range(1, int.MaxValue, ErrorMessage = "Choose the vessel")] int VesselId);
public record ConfirmResult(int Confirmed, decimal ReceivedMt, int BagsDispatched);
public record RejectTicketRequest([Required] string Reason);
public record SimulateTicketRequest(TicketDirection Direction, string? FileNo, int? BagSizeId);

// ---------- stock ----------
public record BagLineDto(int BagSizeId, string BagSize, int Kg, int Made, int Lost, int Dispatched, int OnHand, decimal OnHandMt);

public record StockRowDto(
    string FileNo, string Client, string Product, string Vessel, int DefaultBagSizeId,
    decimal ReceivedMt, decimal BulkOnHandMt, int BagsMade, int BagsOnHand, decimal BaggedOnHandMt, decimal DispatchedMt, decimal LossMt,
    int TornBags, int RebaggedBags, decimal OnHandMt, bool BaggingClosed, bool Reconciles, decimal ReconDiffMt,
    int DaysInStore, int ChargeableDays, decimal StorageAccrued, List<BagLineDto> Bags,
    int PendingBaggingEntries, decimal PendingBaggingMt);

public record BaggingRequest([Required] string FileNo, [Range(1, int.MaxValue)] int BagSizeId, BaggingShift Shift, [Range(0.001, 100_000)] decimal BulkMt, [Range(1, 10_000_000)] int Bags);

/// <summary>A bagging shift waiting for (or given) a second user's approval.</summary>
public record BaggingEntryDto(int Id, string FileNo, string Client, string Vessel, DateOnly OccurredOn, BaggingShift Shift,
    int BagSizeId, string BagSize, int Kg, decimal BulkMt, int Bags, decimal LossMt, ApprovalStatus Status,
    int RequestedById, string RequestedBy, DateTimeOffset RequestedAt, string? DecidedBy, DateTimeOffset? DecidedAt, string? RejectReason);

public record DecisionRequest([MaxLength(300)] string? Reason);

public record MovementDto(long Id, string FileNo, DateOnly OccurredOn, MovementKind Kind, string Reference, string? BagSize, BaggingShift? Shift,
    decimal ReceivedMt, decimal BulkToBagMt, int BagsMade, decimal LossMt, int TornBags, int RebaggedBags, decimal BulkOutMt, int BagsOut, string RecordedBy);

// ---------- billing ----------
public record InvoiceDto(string InvoiceNo, string FileNo, InvoiceKind Kind, string Description, decimal BasisMt, decimal Amount, decimal SignedAmount,
    DateOnly IssuedOn, int ClientId, string Client);

public record FileBillingDto(
    string FileNo, string Client, string Product, string Vessel, List<BillOfLadingDto> BillsOfLading,
    bool HasTariff, bool TariffActive,
    decimal HandlingRate, int AdvancePct, AdvanceBasis AdvanceBasis, bool TrueUp, decimal StorageRate, int FreeDays,
    decimal ReceivedMt, bool BaggingClosed,
    InvoiceDto? Advance, InvoiceDto? Final,
    decimal AdvanceBasisMt, decimal AdvanceAmount, bool CanRaiseAdvance,
    decimal BalancePart, decimal TrueUpAmount, decimal FinalAmount, bool FinalIsCreditNote, bool CanRaiseFinal, string? FinalBlockedReason,
    decimal ActualValue,
    decimal StorageAccrued, decimal StorageInvoiced, decimal StorageOutstanding, int ChargeableDays, bool CanRaiseStorage,
    string? Destination, List<InvoiceRequestDto> PendingRequests);

/// <summary>An invoice waiting for (or given) a second user's approval.</summary>
public record InvoiceRequestDto(int Id, string FileNo, string Client, InvoiceRequestKind Kind, int? ReimbursableId, string Description, decimal Amount,
    ApprovalStatus Status, int RequestedById, string RequestedBy, DateTimeOffset RequestedAt,
    string? DecidedBy, DateTimeOffset? DecidedAt, string? RejectReason, string? InvoiceNo);

public record ReimbursableDto(int Id, string FileNo, string Client, string Vessel, int? PortChargeId, string? PortCharge, string Description, decimal Amount,
    DateOnly PaidOn, string? InvoiceNo, int? PendingRequestId);
/// <summary>A cost line: the port charge type, plus an optional note (the description alone is accepted for other costs).</summary>
public record CreateReimbursableRequest([Required] string FileNo, [MaxLength(200)] string? Description, [Range(0.01, 10_000_000)] decimal Amount, DateOnly? PaidOn,
    int? PortChargeId = null);
public record ReimbursementBatchRequest([Required, MinLength(1), MaxLength(100)] List<CreateReimbursableRequest> Lines);

public record JournalLineDto(JournalSide Side, string Account, decimal Amount);
public record JournalDto(int Id, DateOnly PostedOn, string Reference, string Narration, List<JournalLineDto> Lines);

// ---------- vessel P&L ----------
public record PnlLineDto(string Label, decimal Amount, string Basis);
public record PnlFileDto(string FileNo, string Product);
public record VesselCostDto(int Id, int VesselId, string Vessel, int CostCategoryId, string Category, string Description, decimal Amount, DateOnly PostedOn);

public record VesselPnlDto(
    int VesselId, string Vessel, string Clients, List<PnlFileDto> Files, decimal ReceivedMt,
    List<PnlLineDto> Revenue, List<PnlLineDto> Costs,
    decimal TotalRevenue, decimal TotalCost, decimal GrossProfit, decimal MarginPct, decimal GrossProfitPerMt,
    decimal ReimbursablesPaid, decimal ReimbursablesRecharged,
    List<VesselCostDto> CostEntries);

public record PnlOverviewDto(decimal TotalRevenue, decimal TotalCost, decimal GrossProfit, decimal MarginPct, List<VesselPnlDto> Vessels);

public record CreateVesselCostRequest([Range(1, int.MaxValue)] int VesselId, [Range(1, int.MaxValue)] int CostCategoryId, [MaxLength(200)] string? Description, [Range(0.01, 10_000_000)] decimal Amount);

// ---------- dashboard & portal ----------
public record AlertDto(string Level, string Message);

/// <summary>One file's line on the dashboard; the per-file figures let the dashboard cards add up just the files a filter shows.</summary>
public record FileProgressDto(string FileNo, string Vessel, string Client, string Product, decimal ManifestMt, decimal ReceivedMt,
    decimal DispatchedMt, decimal BaggedOnHandMt, decimal BulkOnHandMt,
    decimal DischargedMt, int BagsOnHand, decimal BillingReady, bool FullyReceived);

public record DashboardDto(
    DateOnly Today, decimal DischargedMt, decimal ManifestMt, decimal BulkOnHandMt, int BagsOnHand, decimal BaggedOnHandMt,
    decimal BillingReady, List<FileProgressDto> Progress, List<AlertDto> Alerts, List<TicketDto> LatestTickets);

public record MilestoneDto(string Label, string State);

public record PortalFileDto(
    string FileNo, string Product, string Vessel, string Voyage, string? Destination, List<string> BlNos, string Status, List<MilestoneDto> Milestones,
    decimal ManifestMt, decimal ReceivedMt, int BagsOnHand, decimal BaggedOnHandMt, List<BagLineDto> Bags, decimal BulkOnHandMt, decimal DispatchedMt,
    decimal StorageAccrued, List<InvoiceDto> Invoices, List<DocumentDto> Documents);

public record PortalDto(int ClientId, string Client, List<PortalFileDto> Files);

/// <summary>Everything printed on an invoice or credit note: the client's details, the file it bills and who approved it.</summary>
public record InvoiceDocumentDto(
    InvoiceDto Invoice,
    string ClientName, string? ClientCode, string? ContactPerson, string? Phone, string? Email, string? Address, string? TaxNumber,
    string FileNo, string Vessel, string Voyage, DateOnly Eta, string Product, string? Destination, List<string> BlNos,
    string? RequestedBy, string? ApprovedBy, DateTimeOffset? ApprovedAt);

// ---------- tariffs ----------
/// <summary>Defaults copied into each new file, plus the company's own direct-cost rates.</summary>
public record TariffDefaultsDto(
    [Range(0.01, 1000)] decimal HandlingRate,
    [Range(1, 99)] int AdvancePct,
    AdvanceBasis AdvanceBasis,
    bool TrueUp,
    [Range(0, 100)] decimal StorageRate,
    [Range(0, 365)] int FreeDays,
    [Range(0, 100)] decimal TolerancePct,
    [Range(1, int.MaxValue)] int DefaultBagSizeId,
    [Range(0, 1000)] decimal DischargeLabourPerMt,
    [Range(0, 1000)] decimal BaggingLabourPerBag,
    [Range(0, 1000)] decimal RebaggingLabourPerBag);

public record FileTariffDto(
    string FileNo, string Client, string Vessel, string Voyage, string Product, bool AdvanceRaised, bool FinalRaised,
    decimal HandlingRate, int AdvancePct, AdvanceBasis AdvanceBasis, bool TrueUp, decimal StorageRate, int FreeDays,
    decimal TolerancePct, int DefaultBagSizeId, string DefaultBagSize,
    bool IsActive, DateOnly? InactivatedOn, DateTimeOffset CreatedAt, string? CreatedBy);

/// <summary>A file that has no tariff yet, offered when creating one.</summary>
public record TariffableFileDto(string FileNo, string Client, string Vessel, string Voyage, string Product);

public record CreateFileTariffRequest(
    [Required] string FileNo,
    [Range(0.01, 1000)] decimal HandlingRate,
    [Range(1, 99)] int AdvancePct,
    AdvanceBasis AdvanceBasis,
    bool TrueUp,
    [Range(0, 100)] decimal StorageRate,
    [Range(0, 365)] int FreeDays,
    [Range(0, 100)] decimal TolerancePct,
    [Range(1, int.MaxValue)] int DefaultBagSizeId);

public record SaveFileTariffRequest(
    [Range(0.01, 1000)] decimal HandlingRate,
    [Range(1, 99)] int AdvancePct,
    AdvanceBasis AdvanceBasis,
    bool TrueUp,
    [Range(0, 100)] decimal StorageRate,
    [Range(0, 365)] int FreeDays,
    [Range(0, 100)] decimal TolerancePct,
    [Range(1, int.MaxValue)] int DefaultBagSizeId);
