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
    create: (u: { username: string; displayName: string; role: T.UserRole; clientName: string | null; password: string }) => post<T.User>('/users', u),
    update: (id: number, u: { displayName: string; role: T.UserRole; clientName: string | null; isActive: boolean }) => put<T.User>(`/users/${id}`, u),
    resetPassword: (id: number, newPassword: string) => post<T.User>(`/users/${id}/reset-password`, { newPassword }),
  },

  dashboard: () => get<T.Dashboard>('/dashboard'),
  lookups: () => get<T.Lookups>('/lookups'),

  files: {
    list: () => get<T.CargoFile[]>('/files'),
    create: (r: T.SaveFileRequest) => post<T.SaveFileResult>('/files', r),
    update: (no: string, r: T.SaveFileRequest) => put<T.SaveFileResult>(`/files/${enc(no)}`, r),
    releaseOrders: (no?: string) => get<T.ReleaseOrder[]>(`/release-orders${q({ fileNo: no })}`),
    addReleaseOrder: (no: string, authorisedBags: number, destination?: string) =>
      post<T.ReleaseOrder>(`/files/${enc(no)}/release-orders`, { authorisedBags, destination }),
  },

  documents: {
    list: (fileNo?: string) => get<T.CargoDocument[]>(`/documents${q({ fileNo })}`),
    upload: (form: FormData) => post<T.CargoDocument>('/documents', form),
    downloadUrl: (id: number) => `/api/documents/${id}/download`,
  },

  weighbridge: {
    summary: () => get<T.TicketSummary>('/weighbridge/summary'),
    tickets: (direction?: T.TicketDirection, status?: T.TicketStatus) => get<T.Ticket[]>(`/weighbridge/tickets${q({ direction, status })}`),
    simulate: (direction: T.TicketDirection) => post<T.Ticket>(`/weighbridge/simulate${q({ direction })}`),
    confirm: (ticketNos: string[]) => post<T.ConfirmResult>('/weighbridge/confirm', { ticketNos }),
    reject: (no: string, reason: string) => post<T.Ticket>(`/weighbridge/tickets/${enc(no)}/reject`, { reason }),
    approveVariance: (no: string) => post<T.Ticket>(`/weighbridge/tickets/${enc(no)}/approve-variance`),
  },

  stock: {
    list: () => get<T.StockRow[]>('/stock'),
    movements: (no: string) => get<T.Movement[]>(`/stock/${enc(no)}/movements`),
    bagging: (fileNo: string, bulkMt: number, bags: number) => post<T.Movement>('/stock/bagging', { fileNo, bulkMt, bags }),
    rebagging: (fileNo: string, tornBags: number, rebaggedBags: number) => post<T.Movement>('/stock/rebagging', { fileNo, tornBags, rebaggedBags }),
    closeBagging: (no: string, force = false) => post<{ receivedMt: number }>(`/stock/${enc(no)}/close-bagging${q({ force: force ? 'true' : undefined })}`),
  },

  billing: {
    files: () => get<T.FileBilling[]>('/billing/files'),
    advance: (no: string) => post<T.Invoice>(`/billing/files/${enc(no)}/advance`),
    final: (no: string) => post<T.Invoice>(`/billing/files/${enc(no)}/final`),
    storage: (no: string) => post<T.Invoice>(`/billing/files/${enc(no)}/storage`),
    invoices: () => get<T.Invoice[]>('/billing/invoices'),
    reimbursables: () => get<T.Reimbursable[]>('/billing/reimbursables'),
    addReimbursable: (fileNo: string, description: string, amount: number) => post<T.Reimbursable>('/billing/reimbursables', { fileNo, description, amount }),
    recharge: (id: number) => post<T.Invoice>(`/billing/reimbursables/${id}/recharge`),
    journals: () => get<T.Journal[]>('/billing/journals'),
  },

  pnl: {
    overview: () => get<T.PnlOverview>('/vessel-pnl'),
    addCost: (vessel: string, category: string, description: string, amount: number) =>
      post<T.VesselCost>('/vessel-pnl/costs', { vessel, category, description, amount }),
    deleteCost: (id: number) => del(`/vessel-pnl/costs/${id}`),
  },

  portal: {
    clients: () => get<string[]>('/portal/clients'),
    get: (client: string) => get<T.Portal>(`/portal${q({ client })}`),
  },

  tariffs: {
    get: () => get<T.Tariff>('/tariffs'),
    save: (t: T.Tariff) => put<T.Tariff>('/tariffs', t),
  },
}
