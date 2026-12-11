import type * as T from './types'

/** Error returned by the API as RFC 7807 problem details. `code` carries machine-readable cases such as `bulk_remaining`. */
export class ApiError extends Error {
  readonly status: number
  readonly code?: string
  constructor(message: string, status: number, code?: string) {
    super(message)
    this.status = status
    this.code = code
  }
}

/** Fired when the session is gone (401) or a temporary password must be changed (403 password_change_required). */
export const AUTH_EVENT = 'oriento:auth'

async function request<R>(method: string, path: string, body?: unknown): Promise<R> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  let payload: BodyInit | undefined
  if (body instanceof FormData) payload = body
  else if (body !== undefined) {
    headers['Content-Type'] = 'application/json'
    payload = JSON.stringify(body)
  }
  const res = await fetch(`/api${path}`, { method, headers, body: payload })
  if (!res.ok) {
    let message = `Request failed (${res.status})`
    let code: string | undefined
    try {
      const p = await res.json()
      code = p.code
      // Model-validation problems list field errors; business rules come back in `title`.
      const fieldErrors = p.errors ? Object.values(p.errors as Record<string, string[]>).flat() : []
      message = fieldErrors.length ? fieldErrors.join('\n') : (p.title ?? message)
    } catch { /* body was not JSON */ }
    if (res.status === 401 && !path.startsWith('/auth/')) {
      message = 'Your session has ended. Please sign in again.'
      window.dispatchEvent(new CustomEvent(AUTH_EVENT, { detail: 'signed-out' }))
    } else if (res.status === 403 && code === 'password_change_required') {
      window.dispatchEvent(new CustomEvent(AUTH_EVENT, { detail: 'must-change' }))
    } else if (res.status === 403 && message.startsWith('Request failed')) {
      message = 'Your role does not allow this.'
    }
    throw new ApiError(message, res.status, code)
  }
  return (res.status === 204 ? undefined : await res.json()) as R
}

const get = <R>(p: string) => request<R>('GET', p)
const post = <R>(p: string, b?: unknown) => request<R>('POST', p, b)
const put = <R>(p: string, b?: unknown) => request<R>('PUT', p, b)
const del = (p: string) => request<void>('DELETE', p)
const q = (params: Record<string, string | undefined>) => {
  const s = new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined) as [string, string][]).toString()
  return s ? `?${s}` : ''
}
const enc = encodeURIComponent

/** CRUD for one master-data list under /api/master/{path}. */
const master = <Row, Save>(path: string) => ({
  list: () => get<Row[]>(`/master/${path}`),
  create: (r: Save) => post<Row>(`/master/${path}`, r),
  update: (id: number, r: Save) => put<Row>(`/master/${path}/${id}`, r),
  remove: (id: number) => del(`/master/${path}/${id}`),
})

export type SaveClient = Omit<T.ClientRow, 'id' | 'inUse'>
export type SaveProduct = Omit<T.ProductRow, 'id' | 'inUse'>
export type SaveVessel = Omit<T.VesselRow, 'id' | 'inUse'>
export type SaveBagSize = Omit<T.BagSizeRow, 'id' | 'inUse'>
export type SaveNamed = Omit<T.MasterRow, 'id' | 'inUse'>

export const api = {
  auth: {
    login: (username: string, password: string) => post<T.Me>('/auth/login', { username, password }),
    logout: () => post<void>('/auth/logout'),
    me: () => get<T.Me>('/auth/me'),
    changePassword: (currentPassword: string, newPassword: string) => post<T.Me>('/auth/change-password', { currentPassword, newPassword }),
  },

  users: {
    list: () => get<T.User[]>('/users'),
    roles: () => get<T.RoleInfo[]>('/users/roles'),
    create: (u: { username: string; displayName: string; role: T.UserRole; clientId: number | null; password: string }) => post<T.User>('/users', u),
    update: (id: number, u: { displayName: string; role: T.UserRole; clientId: number | null; isActive: boolean }) => put<T.User>(`/users/${id}`, u),
    resetPassword: (id: number, newPassword: string) => post<T.User>(`/users/${id}/reset-password`, { newPassword }),
  },

  master: {
    clients: master<T.ClientRow, SaveClient>('clients'),
    products: master<T.ProductRow, SaveProduct>('products'),
    vessels: master<T.VesselRow, SaveVessel>('vessels'),
    bagSizes: master<T.BagSizeRow, SaveBagSize>('bag-sizes'),
    costCategories: master<T.MasterRow, SaveNamed>('cost-categories'),
    documentTypes: master<T.MasterRow, SaveNamed>('document-types'),
    portCharges: master<T.MasterRow, SaveNamed>('port-charges'),
  },

  dashboard: () => get<T.Dashboard>('/dashboard'),
  lookups: () => get<T.Lookups>('/lookups'),

  files: {
    list: () => get<T.CargoFile[]>('/files'),
    create: (r: T.SaveFileRequest) => post<T.SaveFileResult>('/files', r),
    update: (no: string, r: T.SaveFileRequest) => put<T.SaveFileResult>(`/files/${enc(no)}`, r),
  },

  documents: {
    list: (fileNo?: string) => get<T.CargoDocument[]>(`/documents${q({ fileNo })}`),
    upload: (form: FormData) => post<T.CargoDocument>('/documents', form),
    downloadUrl: (id: number) => `/api/documents/${id}/download`,
  },

  weighbridge: {
    summary: () => get<T.TicketSummary>('/weighbridge/summary'),
    tickets: (direction?: T.TicketDirection, status?: T.TicketStatus, vesselId?: number) =>
      get<T.Ticket[]>(`/weighbridge/tickets${q({ direction, status, vesselId: vesselId ? String(vesselId) : undefined })}`),
    simulate: (direction: T.TicketDirection, fileNo?: string, bagSizeId?: number) => post<T.Ticket>('/weighbridge/simulate', { direction, fileNo: fileNo || null, bagSizeId: bagSizeId || null }),
    confirm: (ticketNos: string[], vesselId: number) => post<T.ConfirmResult>('/weighbridge/confirm', { ticketNos, vesselId }),
    reject: (no: string, reason: string) => post<T.Ticket>(`/weighbridge/tickets/${enc(no)}/reject`, { reason }),
    approveVariance: (no: string) => post<T.Ticket>(`/weighbridge/tickets/${enc(no)}/approve-variance`),
    setDemo: (enabled: boolean) => put<{ demoTicketsEnabled: boolean }>('/weighbridge/demo-settings', { enabled }),
    deleteDemo: () => request<{ deleted: number }>('DELETE', '/weighbridge/demo-tickets'),
  },

  stock: {
    list: () => get<T.StockRow[]>('/stock'),
    movements: (no: string) => get<T.Movement[]>(`/stock/${enc(no)}/movements`),
    bagging: (fileNo: string, bagSizeId: number, shift: T.BaggingShift, bulkMt: number, bags: number) => post<T.BaggingEntry>('/stock/bagging', { fileNo, bagSizeId, shift, bulkMt, bags }),
    baggingEntries: (status?: T.ApprovalStatus) => get<T.BaggingEntry[]>(`/stock/bagging${q({ status })}`),
    approveBagging: (id: number) => post<T.BaggingEntry>(`/stock/bagging/${id}/approve`),
    rejectBagging: (id: number, reason: string) => post<T.BaggingEntry>(`/stock/bagging/${id}/reject`, { reason }),
    closeBagging: (no: string, force = false) => post<{ receivedMt: number }>(`/stock/${enc(no)}/close-bagging${q({ force: force ? 'true' : undefined })}`),
  },

  billing: {
    files: () => get<T.FileBilling[]>('/billing/files'),
    advance: (no: string) => post<T.InvoiceRequest>(`/billing/files/${enc(no)}/advance`),
    final: (no: string) => post<T.InvoiceRequest>(`/billing/files/${enc(no)}/final`),
    storage: (no: string) => post<T.InvoiceRequest>(`/billing/files/${enc(no)}/storage`),
    requests: (status?: T.ApprovalStatus) => get<T.InvoiceRequest[]>(`/billing/requests${q({ status })}`),
    approveRequest: (id: number) => post<T.Invoice>(`/billing/requests/${id}/approve`),
    rejectRequest: (id: number, reason: string) => post<T.InvoiceRequest>(`/billing/requests/${id}/reject`, { reason }),
    invoices: () => get<T.Invoice[]>('/billing/invoices'),
    reimbursables: () => get<T.Reimbursable[]>('/billing/reimbursables'),
    addReimbursables: (lines: { fileNo: string; portChargeId: number | null; description: string; amount: number; paidOn: string | null }[]) => post<T.Reimbursable[]>('/billing/reimbursables/batch', { lines }),
    recharge: (id: number) => post<T.InvoiceRequest>(`/billing/reimbursables/${id}/recharge`),
  },

  pnl: {
    overview: () => get<T.PnlOverview>('/vessel-pnl'),
    addCost: (vesselId: number, costCategoryId: number, description: string, amount: number) =>
      post<T.VesselCost>('/vessel-pnl/costs', { vesselId, costCategoryId, description, amount }),
    deleteCost: (id: number) => del(`/vessel-pnl/costs/${id}`),
  },

  portal: {
    clients: () => get<T.Option[]>('/portal/clients'),
    get: (clientId: number) => get<T.Portal>(`/portal${q({ clientId: String(clientId) })}`),
    invoice: (no: string) => get<T.InvoiceDocument>(`/portal/invoices/${enc(no)}`),
  },

  tariffs: {
    list: () => get<T.FileTariff[]>('/tariffs/files'),
    available: () => get<T.TariffableFile[]>('/tariffs/available-files'),
    create: (fileNo: string, r: T.FileTariffRates) => post<T.FileTariff>('/tariffs/files', { fileNo, ...r }),
    update: (fileNo: string, r: T.FileTariffRates) => put<T.FileTariff>(`/tariffs/files/${enc(fileNo)}`, r),
    defaults: () => get<T.TariffDefaults>('/tariffs/defaults'),
    saveDefaults: (d: T.TariffDefaults) => put<T.TariffDefaults>('/tariffs/defaults', d),
  },
}
