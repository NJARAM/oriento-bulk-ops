import { useEffect, useState } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { api } from '../api/client'
import type { BagLine, StockRow } from '../api/types'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { day, f0, f2 } from '../lib/format'

const bagsText = (lines: BagLine[]) => lines.length === 0 ? '—' : lines.map(l => `${f0(l.onHand)} × ${l.bagSize}`).join(', ')

/** Tabs shared by the report pages. */
const REPORTS: [path: string, label: string][] = [['/reports', 'Stock position'], ['/reports/stock-ledger', 'Stock ledger']]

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
