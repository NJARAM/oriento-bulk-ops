// Mirrors the API DTOs (Oriento.Api/Dtos/Dtos.cs). Decimals arrive as numbers, dates as ISO strings.

export type TicketDirection = 'In' | 'Out'
export type TicketStatus = 'Pending' | 'Confirmed' | 'Rejected'
export type InvoiceKind = 'Advance' | 'Final' | 'CreditNote' | 'Storage' | 'Reimbursement'
export type AdvanceBasis = 'Manifest' | 'Discharged'
export type MovementKind = 'Receipt' | 'Bagging' | 'Rebagging' | 'Dispatch'

export interface BillOfLading { blNo: string; consignee: string; quantityMt: number }

export interface CargoFile {
  fileNo: string; vessel: string; voyage: string; eta: string; client: string; product: string
  manifestMt: number; dischargedMt: number; receivedMt: number; dischargeDone: boolean; baggingClosed: boolean
  firstReceiptOn: string | null; status: string; hasInvoices: boolean; manifestLocked: boolean
  billsOfLading: BillOfLading[]
}
export interface SaveFileRequest { vessel: string; voyage: string; eta: string; client: string; product: string; billsOfLading: BillOfLading[] }
export interface SaveFileResult { file: CargoFile; warning: string | null }

export interface ReleaseOrder {
  releaseOrderNo: string; fileNo: string; authorisedBags: number; releasedBags: number; remainingBags: number
  issuedOn: string; destination: string | null
}

export interface CargoDocument { id: number; fileNo: string; blNo: string | null; type: string; fileName: string; hasContent: boolean; sizeBytes: number; uploadedAt: string }

export interface Ticket {
  ticketNo: string; apiRef: string; direction: TicketDirection; truck: string; driver: string
  fileNo: string; client: string; blNos: string[]; releaseOrderNo: string | null; bags: number | null
  grossT: number; tareT: number; netMt: number; expectedMt: number | null; variancePct: number | null; needsVarianceApproval: boolean
  weighedAt: string; status: TicketStatus; confirmedBy: string | null; confirmedAt: string | null
  rejectReason: string | null; varianceApproved: boolean; varianceApprovedBy: string | null
}
export interface TicketSummary { pendingIn: number; pendingOut: number; confirmedToday: number; lastTicketAt: string | null; tolerancePct: number }
export interface ConfirmResult { confirmed: number; receivedMt: number; bagsDispatched: number }

export interface StockRow {
  fileNo: string; client: string; product: string; vessel: string
  receivedMt: number; bulkOnHandMt: number; bagsMade: number; bagsOnHand: number; dispatchedMt: number; lossMt: number
  tornBags: number; rebaggedBags: number; onHandMt: number; baggingClosed: boolean; reconciles: boolean; reconDiffMt: number
  daysInStore: number; chargeableDays: number; storageAccrued: number
}
export interface Movement {
  id: number; fileNo: string; occurredOn: string; kind: MovementKind; reference: string; releaseOrderNo: string | null
  receivedMt: number; bulkToBagMt: number; bagsMade: number; lossMt: number; tornBags: number; rebaggedBags: number
  bulkOutMt: number; bagsOut: number; recordedBy: string
}

export interface Invoice { invoiceNo: string; fileNo: string; kind: InvoiceKind; description: string; basisMt: number; amount: number; signedAmount: number; issuedOn: string; client: string }
export interface FileBilling {
  fileNo: string; client: string; product: string; vessel: string; billsOfLading: BillOfLading[]
  receivedMt: number; baggingClosed: boolean; advance: Invoice | null; final: Invoice | null
  advanceBasisMt: number; advanceAmount: number; canRaiseAdvance: boolean
  balancePart: number; trueUp: number; finalAmount: number; finalIsCreditNote: boolean; canRaiseFinal: boolean; finalBlockedReason: string | null
  actualValue: number; storageAccrued: number; storageInvoiced: number; storageOutstanding: number; chargeableDays: number; canRaiseStorage: boolean
}
export interface Reimbursable { id: number; fileNo: string; description: string; amount: number; paidOn: string; invoiceNo: string | null }
export interface Journal { id: number; postedOn: string; reference: string; narration: string; lines: { side: 'Dr' | 'Cr'; account: string; amount: number }[] }

export interface PnlLine { label: string; amount: number; basis: string }
export interface VesselCost { id: number; vessel: string; category: string; description: string; amount: number; postedOn: string }
export interface VesselPnl {
  vessel: string; clients: string; files: { fileNo: string; product: string }[]; receivedMt: number
  revenue: PnlLine[]; costs: PnlLine[]; totalRevenue: number; totalCost: number; grossProfit: number; marginPct: number; grossProfitPerMt: number
  reimbursablesPaid: number; reimbursablesRecharged: number; costEntries: VesselCost[]
}
export interface PnlOverview { totalRevenue: number; totalCost: number; grossProfit: number; marginPct: number; vessels: VesselPnl[]; categories: string[] }

export interface Alert { level: 'warn' | 'info'; message: string }
export interface FileProgress { fileNo: string; vessel: string; client: string; product: string; manifestMt: number; receivedMt: number; dispatchedMt: number; baggedOnHandMt: number; bulkOnHandMt: number }
export interface Dashboard {
  today: string; dischargedMt: number; manifestMt: number; bulkOnHandMt: number; bagsOnHand: number; bagKg: number
  billingReady: number; progress: FileProgress[]; alerts: Alert[]; latestTickets: Ticket[]
}

export interface PortalFile {
  fileNo: string; product: string; vessel: string; blNos: string[]; milestones: { label: string; state: 'done' | 'current' | 'todo' }[]
  manifestMt: number; receivedMt: number; bagsOnHand: number; bulkOnHandMt: number; dispatchedMt: number; storageAccrued: number
  invoices: Invoice[]; documents: CargoDocument[]
}
export interface Portal { client: string; files: PortalFile[] }

export interface Tariff {
  handlingRate: number; advancePct: number; advanceBasis: AdvanceBasis; trueUp: boolean; storageRate: number; freeDays: number
  bagKg: number; tolerancePct: number; dischargeLabourPerMt: number; baggingLabourPerBag: number; rebaggingLabourPerBag: number
}
export interface Lookups { documentTypes: string[]; costCategories: string[]; clients: string[]; vessels: string[] }

export type UserRole = 'Admin' | 'OperationsManager' | 'DocumentationOfficer' | 'StoresClerk' | 'DispatchClerk' | 'Supervisor' | 'FinanceOfficer' | 'Client'
export type Permission =
  | 'Staff' | 'ManageFiles' | 'ConfirmInbound' | 'ConfirmOutbound' | 'SimulateTickets' | 'ApproveVariance'
  | 'PostBagging' | 'PostRebagging' | 'CloseBagging' | 'ManageBilling' | 'ManageCosts' | 'ManageTariffs' | 'ManageUsers' | 'ViewPortal'
export interface Me { id: number; username: string; displayName: string; role: UserRole; clientName: string | null; mustChangePassword: boolean; permissions: Permission[] }
export interface User { id: number; username: string; displayName: string; role: UserRole; clientName: string | null; isActive: boolean; mustChangePassword: boolean; createdAt: string; lastLoginAt: string | null }
export interface RoleInfo { role: UserRole; label: string; permissions: Permission[] }
