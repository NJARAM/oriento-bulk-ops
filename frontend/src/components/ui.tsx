import { Link } from 'react-router'
import type { ReactNode } from 'react'

export function Pill({ tone, children }: { tone?: 'ok' | 'warn' | 'info'; children: ReactNode }) {
  return <span className={`pill${tone ? ` ${tone}` : ''}`}>{children}</span>
}

export function Kpi({ value, label, hot, live, card = true }: { value: ReactNode; label: ReactNode; hot?: boolean; live?: boolean; card?: boolean }) {
  return (
    <div className={`${card ? 'card ' : ''}kpi${hot ? ' hot' : ''}${live ? ' live' : ''}`}>
      <b>{value}</b>
      <span>{label}</span>
    </div>
  )
}

export function PageHeader({ title, sub }: { title: string; sub?: ReactNode }) {
  return (
    <>
      <h2>{title}</h2>
      {sub && <p className="sub">{sub}</p>}
    </>
  )
}

/** Shows loading / error states for a page's data and renders children once it has arrived. */
export function Loader<T>({ data, error, children }: { data: T | undefined; error?: string; children: (d: T) => ReactNode }) {
  if (error && data === undefined) return <div className="card err">Could not load: {error}</div>
  if (data === undefined) return <p className="calc">Loading…</p>
  return <>{children(data)}</>
}

export function Bar({ parts }: { parts: { pct: number; color: string }[] }) {
  return (
    <div className="bar">
      {parts.map((p, i) => <i key={i} style={{ width: `${Math.max(0, Math.min(100, p.pct)).toFixed(1)}%`, background: p.color }} />)}
    </div>
  )
}

/** Preview and download links for one invoice (download opens the print dialog in a new tab: "Save as PDF"). */
export function InvoiceLinks({ no }: { no: string }) {
  const href = `/invoices/${encodeURIComponent(no)}`
  return (
    <span className="nw inv-links">
      <Link to={href}>Preview</Link> · <a href={`${href}?download=1`} target="_blank" rel="noopener">Download</a>
    </span>
  )
}
