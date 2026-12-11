import { useEffect, useState, type ReactNode } from 'react'
import { Navigate, NavLink, Outlet, useLocation } from 'react-router'
import { api } from '../api/client'
import type { Permission } from '../api/types'
import { day } from '../lib/format'
import { useApp } from './AppContext'
import { roleLabel, useAuth } from './AuthContext'

const ICONS: Record<string, string> = {
  dashboard: '<rect x="3" y="3" width="7" height="9" rx="1.5"/><rect x="14" y="3" width="7" height="5" rx="1.5"/><rect x="14" y="12" width="7" height="9" rx="1.5"/><rect x="3" y="16" width="7" height="5" rx="1.5"/>',
  documentation: '<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M9 13h6M9 17h6"/>',
  weighbridge: '<path d="M3 17h18M5 17V9h9v8M14 12h4l3 3v2"/><circle cx="8" cy="19" r="1.6"/><circle cx="17" cy="19" r="1.6"/>',
  stock: '<path d="M21 8l-9-5-9 5 9 5 9-5z"/><path d="M3 8v8l9 5 9-5V8M12 13v8"/>',
  billing: '<rect x="4" y="3" width="16" height="18" rx="2"/><path d="M8 8h8M8 12h8M8 16h5"/>',
  'vessel-pl': '<path d="M4 19V5M4 19h16M8 15l4-4 3 3 5-6"/>',
  reports: '<path d="M6 3h9l4 4v14H6z"/><path d="M15 3v4h4M9 17v-3M12 17v-6M15 17v-4"/>',
  portal: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>',
  tariffs: '<circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M2 12h3M19 12h3M4.9 19.1 7 17M17 7l2.1-2.1"/>',
  master: '<path d="M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3z"/><path d="M4 6v6c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12v6c0 1.7 3.6 3 8 3s8-1.3 8-3v-6"/>',
  users: '<circle cx="9" cy="8" r="3.5"/><path d="M2.5 20a6.5 6.5 0 0 1 13 0M16 4.5a3.5 3.5 0 0 1 0 7M18.5 20a6.5 6.5 0 0 0-3-5.5"/>',
}

/** Navigation entries and the permission needed to see each one. */
export const NAV: [path: string, key: string, label: string, perm: Permission, sub?: boolean][] = [
  ['/', 'dashboard', 'Dashboard', 'Staff'],
  ['/documentation', 'documentation', 'Documentation', 'Staff'],
  ['/weighbridge', 'weighbridge', 'Weighbridge', 'Staff'],
  ['/stock', 'stock', 'Stock control', 'Staff'],
  ['/billing', 'billing', 'Billing', 'Staff'],
  ['/billing/reimbursements', 'reimbursements', 'Reimbursements', 'Staff', true],
  ['/vessel-pl', 'vessel-pl', 'Vessel P&L', 'Staff'],
  ['/reports', 'reports', 'Reports', 'Staff'],
  ['/reports/stock-ledger', 'stock-ledger', 'Stock ledger', 'Staff', true],
  ['/reports/weight-variance', 'weight-variance', 'Weight variance', 'Staff', true],
  ['/portal', 'portal', 'Client portal', 'ViewPortal'],
  ['/tariffs', 'tariffs', 'Tariffs', 'Staff'],
  ['/master-data', 'master', 'Master data', 'Staff'],
  ['/users', 'users', 'Users & roles', 'ManageUsers'],
]

/** Route guard: sends users without the permission to the page they can use. */
export function RequirePerm({ perm, children }: { perm: Permission; children: ReactNode }) {
  const { can } = useAuth()
  if (can(perm)) return <>{children}</>
  return <Navigate to={can('Staff') ? '/' : '/portal'} replace />
}

/** Labels each cell of a `.stack` table with its column header so rows stack readably on phones. */
function useStackLabels() {
  useEffect(() => {
    const label = () => {
      for (const c of document.querySelectorAll<HTMLTableCellElement>('.stack td:not([data-l])')) {
        let i = 0
        let p = c.previousElementSibling as HTMLTableCellElement | null
        while (p) { i += p.colSpan; p = p.previousElementSibling as HTMLTableCellElement | null }
        c.dataset.l = c.closest('table')?.rows[0]?.cells[i]?.textContent ?? ''
      }
    }
    const mo = new MutationObserver(label)
    mo.observe(document.body, { childList: true, subtree: true })
    label()
    return () => mo.disconnect()
  }, [])
}

export default function Layout() {
  const { version } = useApp()
  const { me, can, logout } = useAuth()
  const location = useLocation()
  const [pending, setPending] = useState(0)
  useStackLabels()
  const staff = !!me && can('Staff') && !me.mustChangePassword

  useEffect(() => {
    if (!staff) return
    let live = true
    const load = () => api.weighbridge.summary().then(s => live && setPending(s.pendingIn + s.pendingOut)).catch(() => {})
    void load()
    const id = window.setInterval(load, 15000)
    return () => { live = false; window.clearInterval(id) }
  }, [version, staff])

  if (me === undefined) return <main><p className="calc">Loading…</p></main>
  if (me === null) return <Navigate to="/login" replace state={{ from: location.pathname }} />
  if (me.mustChangePassword && location.pathname !== '/account') return <Navigate to="/account" replace />

  const today = day(new Date().toISOString())
  const items = me.mustChangePassword ? [] : NAV.filter(([, , , perm]) => can(perm))

  return (
    <>
      <header className="side">
        <div className="brand">
          <span className="logo-plate"><img src="/oriento-logo.png" alt="Oriento" width="185" height="125" /></span>
          <div className="brand-tag">Bulk Operations</div>
          <small>Today {today}</small>
        </div>
        <nav aria-label="Modules">
          {items.map(([path, key, label, , sub]) => (
            <NavLink key={key} to={path} end={path === '/' || path === '/billing' || path === '/reports'} className={sub ? 'sub' : undefined}>
              {sub ? <span className="sub-dot" aria-hidden="true" /> : <svg viewBox="0 0 24 24" aria-hidden="true" dangerouslySetInnerHTML={{ __html: ICONS[key] }} />}
              <span>{label}</span>
              {key === 'weighbridge' && pending > 0 && <span className="badge" aria-label={`${pending} tickets pending`}>{pending}</span>}
            </NavLink>
          ))}
        </nav>
        <div className="side-foot">
          <NavLink to="/account" className="who">
            <b>{me.displayName}</b>
            <span>{roleLabel[me.role]}{me.clientName ? ` · ${me.clientName}` : ''}</span>
          </NavLink>
          <button className="signout" onClick={() => void logout()}>Sign out</button>
        </div>
      </header>
      <main>
        <Outlet />
      </main>
    </>
  )
}
