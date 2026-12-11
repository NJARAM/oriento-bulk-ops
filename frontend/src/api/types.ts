// Mirrors the API DTOs (Oriento.Api/Dtos). Decimals arrive as numbers, dates as ISO strings.

export type TicketDirection = 'In' | 'Out'
export type TicketStatus = 'Pending' | 'Confirmed' | 'Rejected'
export type InvoiceKind = 'Advance' | 'Final' | 'CreditNote' | 'Storage' | 'Reimbursement'
export type AdvanceBasis = 'Manifest' | 'Discharged'
export type MovementKind = 'Receipt' | 'Bagging' | 'Rebagging' | 'Dispatch'
export type BaggingShift = 'Day' | 'Night'
export type ApprovalStatus = 'Pending' | 'Approved' | 'Rejected'
export type InvoiceRequestKind = 'Advance' | 'Final' | 'Storage' | 'Recharge'

// ---------- master data ----------
export interface Option { id: number; name: string }
export interface BagSizeOption extends Option { kg: number }
export interface Lookups {
  clients: Option[]; products: Option[]; vessels: Option[]
  costCategories: Option[]; bagSizes: BagSizeOption[]; documentTypes: Option[]
  portCharges: Option[]; destinations: string[]
}
export interface MasterRow { id: number; name: string; isActive: boolean; inUse: boolean }
export interface ClientRow extends MasterRow { code: string | null; contactPerson: string | null; phone: string | null; email: string | null; address: string | null; taxNumber: string | null }
export interface ProductRow extends MasterRow { description: string | null }
export interface VesselRow extends MasterRow { imoNumber: string | null }
export interface BagSizeRow extends MasterRow { kg: number }

// ---------- files ----------
export interface BillOfLading { blNo: string; quantityMt: number }
export interface CargoFile {
  fileNo: string; vesselId: number; vessel: string; voyage: string; eta: string
  clientId: number; client: string; productId: number; product: string; destination: string | null
  manifestMt: number; dischargedMt: number; receivedMt: number; dischargeDone: boolean; baggingClosed: boolean
  firstReceiptOn: string | null; status: string; hasInvoices: boolean; manifestLocked: boolean
  billsOfLading: BillOfLading[]
}
export interface SaveFileRequest { vessel: string; voyage: string; eta: string; clientId: number; productId: number; destination: string; billsOfLading: BillOfLading[] }
export interface SaveFileResult { file: CargoFile; warning: string | null }

export interface CargoDocument { id: number; fileNo: string; blNo: string | null; documentTypeId: number; type: string; fileName: string; hasContent: boolean; sizeBytes: number; uploadedAt: string }

// ---------- weighbridge ----------
export interface Ticket {
  ticketNo: string; apiRef: string; direction: TicketDirection; truck: string; driver: string
  fileNo: string; client: string; vesselId: number; vessel: string; blNos: string[]
  bags: number | null; bagSizeId: number | null; bagSize: string | null
  grossT: number; tareT: number; netMt: number; expectedMt: number | null; variancePct: number | null; tolerancePct: number; outsideTolerance: boolean
  weighedAt: string; status: TicketStatus; confirmedBy: string | null; confirmedAt: string | null
  rejectReason: string | null; varianceApproved: boolean; varianceApprovedBy: string | null; isDemo: boolean
}
export interface TicketSummary { pendingIn: number; pendingOut: number; confirmedToday: number; lastTicketAt: string | null; demoTicketsEnabled: boolean; pendingDemo: number }
export interface ConfirmResult { confirmed: number; receivedMt: number; bagsDispatched: number }

// ---------- stock ----------
export interface BagLine { bagSizeId: number; bagSize: string; kg: number; made: number; lost: number; dispatched: number; onHand: number; onHandMt: number }
export interface StockRow {
  fileNo: string; client: string; product: string; vessel: string; defaultBagSizeId: number
  receivedMt: number; bulkOnHandMt: number; bagsMade: number; bagsOnHand: number; baggedOnHandMt: number; dispatchedMt: number; lossMt: number
  tornBags: number; rebaggedBags: number; onHandMt: number; baggingClosed: boolean; reconciles: boolean; reconDiffMt: number
  daysInStore: number; chargeableDays: number; storageAccrued: number; bags: BagLine[]
  pendingBaggingEntries: number; pendingBaggingMt: number
}
export interface BaggingEntry {
  id: number; fileNo: string; client: string; vessel: string; occurredOn: string; shift: BaggingShift
  bagSizeId: number; bagSize: string; kg: number; bulkMt: number; bags: number; lossMt: number; status: ApprovalStatus
  requestedById: number; requestedBy: string; requestedAt: string; decidedBy: string | null; decidedAt: string | null; rejectReason: string | null
}
export interface Movement {
  id: number; fileNo: string; occurredOn: string; kind: MovementKind; reference: string; bagSize: string | null; shift: BaggingShift | null
  receivedMt: number; bulkToBagMt: number; bagsMade: number; lossMt: number; tornBags: number; rebaggedBags: number
  bulkOutMt: number; bagsOut: number; recordedBy: string
}

// ---------- billing ----------
export interface Invoice { invoiceNo: string; fileNo: string; kind: InvoiceKind; description: string; basisMt: number; amount: number; signedAmount: number; issuedOn: string; clientId: number; client: string }
export interface FileBilling {
  fileNo: string; client: string; product: string; vessel: string; billsOfLading: BillOfLading[]
  hasTariff: boolean; tariffActive: boolean
  handlingRate: number; advancePct: number; advanceBasis: AdvanceBasis; trueUp: boolean; storageRate: number; freeDays: number
  receivedMt: number; baggingClosed: boolean; advance: Invoice | null; final: Invoice | null
  advanceBasisMt: number; advanceAmount: number; canRaiseAdvance: boolean
  balancePart: number; trueUpAmount: number; finalAmount: number; finalIsCreditNote: boolean; canRaiseFinal: boolean; finalBlockedReason: string | null
  actualValue: number; storageAccrued: number; storageInvoiced: number; storageOutstanding: number; chargeableDays: number; canRaiseStorage: boolean
  destination: string | null; pendingRequests: InvoiceRequest[]
}
export interface InvoiceRequest {
  id: number; fileNo: string; client: string; kind: InvoiceRequestKind; reimbursableId: number | null; description: string; amount: number
  status: ApprovalStatus; requestedById: number; requestedBy: string; requestedAt: string
  decidedBy: string | null; decidedAt: string | null; rejectReason: string | null; invoiceNo: string | null
}
export interface Reimbursable {
  id: number; fileNo: string; client: string; vessel: string; portChargeId: number | null; portCharge: string | null
  description: string; amount: number; paidOn: string; invoiceNo: string | null; pendingRequestId: number | null
}

// ---------- vessel P&L ----------
export interface PnlLine { label: string; amount: number; basis: string }
export interface VesselCost { id: number; vesselId: number; vessel: string; costCategoryId: number; category: string; description: string; amount: number; postedOn: string }
export interface VesselPnl {
  vesselId: number; vessel: string; clients: string; files: { fileNo: string; product: string }[]; receivedMt: number
  revenue: PnlLine[]; costs: PnlLine[]; totalRevenue: number; totalCost: number; grossProfit: number; marginPct: number; grossProfitPerMt: number
  reimbursablesPaid: number; reimbursablesRecharged: number; costEntries: VesselCost[]
}
export interface PnlOverview { totalRevenue: number; totalCost: number; grossProfit: number; marginPct: number; vessels: VesselPnl[] }

// ---------- dashboard & portal ----------
export interface Alert { level: 'warn' | 'info'; message: string }
export interface FileProgress {
  fileNo: string; vessel: string; client: string; product: string; manifestMt: number; receivedMt: number; dispatchedMt: number; baggedOnHandMt: number; bulkOnHandMt: number
  dischargedMt: number; bagsOnHand: number; billingReady: number; fullyReceived: boolean
}
export interface Dashboard {
  today: string; dischargedMt: number; manifestMt: number; bulkOnHandMt: number; bagsOnHand: number; baggedOnHandMt: number
  billingReady: number; progress: FileProgress[]; alerts: Alert[]; latestTickets: Ticket[]
}
export interface PortalFile {
  fileNo: string; product: string; vessel: string; voyage: string; destination: string | null; blNos: string[]; status: string
  milestones: { label: string; state: 'done' | 'current' | 'todo' }[]
  manifestMt: number; receivedMt: number; bagsOnHand: number; baggedOnHandMt: number; bags: BagLine[]; bulkOnHandMt: number; dispatchedMt: number; storageAccrued: number
  invoices: Invoice[]; documents: CargoDocument[]
}
export interface Portal { clientId: number; client: string; files: PortalFile[] }
export interface InvoiceDocument {
  invoice: Invoice
  clientName: string; clientCode: string | null; contactPerson: string | null; phone: string | null; email: string | null; address: string | null; taxNumber: string | null
  fileNo: string; vessel: string; voyage: string; eta: string; product: string; destination: string | null; blNos: string[]
  requestedBy: string | null; approvedBy: string | null; approvedAt: string | null
}

// ---------- tariffs ----------
export interface TariffDefaults {
  handlingRate: number; advancePct: number; advanceBasis: AdvanceBasis; trueUp: boolean; storageRate: number; freeDays: number
  tolerancePct: number; defaultBagSizeId: number; dischargeLabourPerMt: number; baggingLabourPerBag: number; rebaggingLabourPerBag: number
}
export interface FileTariffRates {
  handlingRate: number; advancePct: number; advanceBasis: AdvanceBasis; trueUp: boolean; storageRate: number; freeDays: number
  tolerancePct: number; defaultBagSizeId: number
}
export interface FileTariff extends FileTariffRates {
  fileNo: string; client: string; vessel: string; voyage: string; product: string; advanceRaised: boolean; finalRaised: boolean
  defaultBagSize: string; isActive: boolean; inactivatedOn: string | null; createdAt: string; createdBy: string | null
}
export interface TariffableFile { fileNo: string; client: string; vessel: string; voyage: string; product: string }

// ---------- users ----------
export type UserRole = 'Admin' | 'OperationsManager' | 'DocumentationOfficer' | 'StoresClerk' | 'DispatchClerk' | 'Supervisor' | 'FinanceOfficer' | 'Client'
export type Permission =
  | 'Staff' | 'ManageFiles' | 'ConfirmInbound' | 'ConfirmOutbound' | 'SimulateTickets'
  | 'PostBagging' | 'CloseBagging' | 'ApproveBagging' | 'ApproveInvoices' | 'ManageBilling' | 'ManageCosts' | 'ManageTariffs' | 'ManageUsers'
  | 'ManageMasterData' | 'ManageSettings' | 'ViewPortal'
export interface Me { id: number; username: string; displayName: string; role: UserRole; clientId: number | null; clientName: string | null; mustChangePassword: boolean; permissions: Permission[] }
export interface User { id: number; username: string; displayName: string; role: UserRole; clientId: number | null; clientName: string | null; isActive: boolean; mustChangePassword: boolean; createdAt: string; lastLoginAt: string | null }
export interface RoleInfo { role: UserRole; label: string; permissions: Permission[] }
