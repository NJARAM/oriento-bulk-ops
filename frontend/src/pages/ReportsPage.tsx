import { useEffect, useState } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { api } from '../api/client'
import type { BagLine, StockRow } from '../api/types'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { day, f0, f2, signed, stamp } from '../lib/format'

const bagsText = (lines: BagLine[]) => lines.length === 0 ? '—' : lines.map(l => `${f0(l.onHand)} × ${l.bagSize}`).join(', ')

/** Tabs shared by the report pages. */
const REPORTS: [path: string, label: string][] = [['/reports', 'Stock position'], ['/reports/stock-ledger', 'Stock ledger'], ['/reports/weight-variance', 'Weight variance']]

function ReportTabs() {
  const { pathname } = useLocation()
  const navigate = useNavigate()
  return (
    <div className="row" role="tablist" style={{ gap: 6, marginBottom: 16 }}>
      {REPORTS.map(([path, label]) => (
        <button key={path} role="tab" aria-selected={pathname === path} className={pathname === path ? '' : 'gh'} style={{ flex: '1 1 auto' }} onClick={() => navigate(path)}>{label}</button>
      ))}
    </div>
  )
}

/** Receipt, bagging and dispatch per file, by bag size, reconciled from the stock ledger. */
export function StockPositionReport() {
  const rows = useApi(api.stock.list)
  return (
    <>
      <PageHeader title="Reports" sub="Stock position per file: receipt, bagging and dispatch by bag size, reconciled from the stock ledger." />
      <ReportTabs />
      <div className="card scroll">
        <Loader data={rows.data} error={rows.error}>
          {list => (
            <table className="stack">
              <thead><tr>
                <th>File no.</th><th className="n">Received MT</th><th className="n">Bulk on hand</th><th>Bags on hand</th>
                <th className="n">Bagged MT</th><th className="n">Dispatched MT</th><th className="n">Loss MT</th>
                <th className="n">Storage accrued</th><th>Bagging</th><th>Reconciles</th>
              </tr></thead>
              <tbody>
                {list.map((s: StockRow) => (
                  <tr key={s.fileNo}>
                    <td><b>{s.fileNo}</b><br /><span className="calc">{s.vessel} · {s.client} · {s.product}</span></td>
                    <td className="n">{f2(s.receivedMt)}</td><td className="n">{f2(s.bulkOnHandMt)}</td>
                    <td>{bagsText(s.bags.filter(l => l.onHand !== 0))}</td>
                    <td className="n">{f2(s.baggedOnHandMt)}</td><td className="n">{f2(s.dispatchedMt)}</td><td className="n">{f2(s.lossMt)}</td>
                    <td className="n">{f2(s.storageAccrued)}<br /><span className="calc">{s.chargeableDays} chargeable days</span></td>
                    <td>{s.baggingClosed ? <Pill tone="ok">Closed</Pill> : s.bagsMade ? <Pill tone="info">In progress</Pill> : <Pill>Not started</Pill>}
                      {s.pendingBaggingEntries > 0 && <><br /><span className="calc">{s.pendingBaggingEntries} awaiting approval</span></>}</td>
                    <td>{s.reconciles ? <Pill tone="ok">Yes</Pill> : <Pill tone="warn">{f2(s.reconDiffMt)} MT</Pill>}</td>
                  </tr>
                ))}
                {list.length === 0 && <tr><td colSpan={10}>No files yet.</td></tr>}
              </tbody>
            </table>
          )}
        </Loader>
        <p className="note">Check: received = dispatched + stock on hand + approved handling loss. Bagged MT = bags on hand × bag weight, per size. Storage accrues daily on the closing balance after each file's free days. Bagging awaiting approval is not in these figures yet.</p>
      </div>
    </>
  )
}

/** Every stock movement on one file, newest first. */
export function StockLedgerReport() {
  const rows = useApi(api.stock.list)
  const [ledgerFile, setLedgerFile] = useState('')
  useEffect(() => { if (!ledgerFile && rows.data?.length) setLedgerFile(rows.data[0].fileNo) }, [rows.data, ledgerFile])
  const movements = useApi(() => ledgerFile ? api.stock.movements(ledgerFile) : Promise.resolve([]), [ledgerFile])

  return (
    <>
      <PageHeader title="Reports" sub="Stock ledger: every receipt, approved bagging shift and dispatch on a file." />
      <ReportTabs />
      <div className="card">
        <div className="row between">
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Stock ledger</h3>
          <div style={{ flex: '0 1 320px' }}>
            <label htmlFor="lf" className="sr">File</label>
            <select id="lf" value={ledgerFile} onChange={e => setLedgerFile(e.target.value)}>
              {(rows.data ?? []).map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
            </select>
          </div>
        </div>
        <div className="scroll" style={{ marginTop: 10, maxHeight: 620, overflowY: 'auto' }}>
          <table className="stack">
            <thead><tr><th>Date</th><th>Movement</th><th>Shift</th><th>Reference</th><th>Bag size</th><th className="n">Received MT</th><th className="n">Bulk to bag</th><th className="n">Bags made</th><th className="n">Bags out</th><th className="n">Loss MT</th><th>By</th></tr></thead>
            <tbody>
              {(movements.data ?? []).map(m => (
                <tr key={m.id}>
                  <td>{day(m.occurredOn)}</td><td>{m.kind}</td><td>{m.shift ?? ''}</td><td>{m.reference}</td><td>{m.bagSize ?? ''}</td>
                  <td className="n">{m.receivedMt ? f2(m.receivedMt) : ''}</td><td className="n">{m.bulkToBagMt ? f2(m.bulkToBagMt) : ''}</td>
                  <td className="n">{m.bagsMade ? f0(m.bagsMade) : m.tornBags ? `−${f0(m.tornBags - m.rebaggedBags)}` : ''}</td>
                  <td className="n">{m.bagsOut ? f0(m.bagsOut) : ''}</td><td className="n">{m.lossMt ? f2(m.lossMt) : ''}</td><td>{m.recordedBy}</td>
                </tr>
              ))}
              {movements.data?.length === 0 && <tr><td colSpan={11}>No movements yet.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}

const isoDay = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`

/** Outbound tickets: expected weight (bags × bag size) against the weighbridge net weight, flagged when outside the file's tolerance. */
export function WeightVarianceReport() {
  const [to, setTo] = useState(() => isoDay(new Date()))
  const [from, setFrom] = useState(() => { const d = new Date(); d.setDate(d.getDate() - 29); return isoDay(d) })
  const [outsideOnly, setOutsideOnly] = useState(false)
  const data = useApi(() => api.weighbridge.variance(from, to), [from, to])
  const all = data.data ?? []
  const rows = outsideOnly ? all.filter(t => t.outsideTolerance) : all
  const expected = rows.reduce((a, t) => a + (t.expectedMt ?? 0), 0)
  const net = rows.reduce((a, t) => a + t.netMt, 0)
  const outside = all.filter(t => t.outsideTolerance).length

  return (
    <>
      <PageHeader title="Reports" sub="Weight variance: each outbound truck's net weight against the expected weight of the bags on it (bags × bag size), compared with the file's tolerance." />
      <ReportTabs />
      <div className="card">
        <div className="row" style={{ alignItems: 'end' }}>
          <div style={{ flex: '0 1 180px' }}><label htmlFor="vf">From</label><input id="vf" type="date" value={from} max={to} onChange={e => e.target.value && setFrom(e.target.value)} /></div>
          <div style={{ flex: '0 1 180px' }}><label htmlFor="vt">To</label><input id="vt" type="date" value={to} min={from} onChange={e => e.target.value && setTo(e.target.value)} /></div>
          <label className="none" style={{ display: 'flex', gap: 8, alignItems: 'center', margin: '0 0 12px', color: 'var(--ink)' }}>
            <input type="checkbox" checked={outsideOnly} onChange={e => setOutsideOnly(e.target.checked)} /> Outside tolerance only
          </label>
        </div>
        <p className="calc" style={{ margin: '10px 0 0' }}>
          <b>{rows.length}</b> truck{rows.length === 1 ? '' : 's'} · <b>{outside}</b> outside tolerance · expected <span className="mono">{f2(expected)} MT</span> ·
          net <span className="mono">{f2(net)} MT</span> · difference <span className="mono">{signed(net - expected)} MT{expected ? ` (${signed((net - expected) / expected * 100)}%)` : ''}</span>
        </p>
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={data.data} error={data.error}>
            {() => (
              <table className="stack">
                <thead><tr>
                  <th>Ticket</th><th>Weighed</th><th>File no.</th><th>Vessel</th><th>Bag size</th><th className="n">Bags</th>
                  <th className="n">Expected MT</th><th className="n">Net MT</th><th className="n">Difference MT</th><th className="n">Variance</th><th className="n">Tolerance</th><th>Status</th>
                </tr></thead>
                <tbody>
                  {rows.map(t => (
                    <tr key={t.ticketNo}>
                      <td className="nw"><b>{t.ticketNo}</b>{t.isDemo && <> <Pill>Demo</Pill></>}<br /><span className="calc">{t.truck}</span></td>
                      <td className="nw">{stamp(t.weighedAt)}</td>
                      <td className="nw">{t.fileNo}<br /><span className="calc">{t.client}</span></td>
                      <td>{t.vessel}</td><td className="nw">{t.bagSize ?? '—'}</td><td className="n">{f0(t.bags ?? 0)}</td>
                      <td className="n">{f2(t.expectedMt ?? 0)}</td><td className="n">{f2(t.netMt)}</td><td className="n">{signed(t.netMt - (t.expectedMt ?? 0))}</td>
                      <td className="n" style={{ color: t.outsideTolerance ? 'var(--red)' : undefined, fontWeight: t.outsideTolerance ? 700 : undefined }}>{signed(t.variancePct ?? 0)}%</td>
                      <td className="n">±{t.tolerancePct}%</td>
                      <td>{t.outsideTolerance ? <Pill tone="warn">Outside</Pill> : <Pill tone="ok">Within</Pill>}<br />
                        <span className="calc">{t.status === 'Confirmed' ? `Dispatched · ${t.confirmedBy}` : 'Pending'}{t.varianceApproved ? ` · approved by ${t.varianceApprovedBy}` : ''}</span></td>
                    </tr>
                  ))}
                  {rows.length === 0 && <tr><td colSpan={12}>No outbound tickets {outsideOnly ? 'outside tolerance ' : ''}in this period.</td></tr>}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
        <p className="note">Rejected tickets are left out. Variance = (net − expected) ÷ expected; the tolerance is the one on each file's tariff.</p>
      </div>
    </>
  )
}
