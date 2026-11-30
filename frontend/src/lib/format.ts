const n0 = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 })
const n2 = new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

export const f0 = (v: number) => n0.format(Math.round(v))
export const f2 = (v: number) => n2.format(v)
export const usd = (v: number) => `USD ${f2(v)}`
export const usdShort = (v: number) => `$${f2(v)}`
export const signed = (v: number) => `${v >= 0 ? '+' : ''}${f2(v)}`

const dayFmt = new Intl.DateTimeFormat('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
const timeFmt = new Intl.DateTimeFormat('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit', timeZone: 'Africa/Dar_es_Salaam' })

/** "2026-11-23" → "23 Nov 2026" (date-only values, no time-zone shift). */
export const day = (iso: string | null | undefined) => {
  if (!iso) return '—'
  const [y, m, d] = iso.slice(0, 10).split('-').map(Number)
  return dayFmt.format(new Date(Date.UTC(y, m - 1, d)))
}
/** Timestamp shown in terminal time (EAT). */
export const stamp = (iso: string | null | undefined) => (iso ? timeFmt.format(new Date(iso)) : '—')

export const kindLabel: Record<string, string> = {
  Advance: 'Advance', Final: 'Final', CreditNote: 'Credit note', Storage: 'Storage', Reimbursement: 'Reimbursement',
}
