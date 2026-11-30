import { useEffect, useState } from 'react'
import { api, ApiError } from '../api/client'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useApp } from '../components/AppContext'
import { useAuth } from '../components/AuthContext'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2 } from '../lib/format'

export default function StockPage() {
  const rows = useApi(api.stock.list)
  const tariff = useApi(api.tariffs.get)
  const { run, busy } = useAction()
  const { toast, changed } = useApp()
  const { can } = useAuth()
  const bagKg = tariff.data?.bagKg ?? 50

  const openFiles = (rows.data ?? []).filter(r => r.receivedMt > 0 && !r.baggingClosed)
  const bagged = (rows.data ?? []).filter(r => r.bagsOnHand > 0)

  const [bFile, setBFile] = useState('')
  const [bulk, setBulk] = useState('500')
  const [bags, setBags] = useState('9985')
  const [rFile, setRFile] = useState('')
  const [torn, setTorn] = useState('40')
  const [rebag, setRebag] = useState('38')
  const [ledgerFile, setLedgerFile] = useState('')

  useEffect(() => { if (!openFiles.some(f => f.fileNo === bFile)) setBFile(openFiles[0]?.fileNo ?? '') }, [openFiles, bFile])
  useEffect(() => { if (!bagged.some(f => f.fileNo === rFile)) setRFile(bagged[0]?.fileNo ?? '') }, [bagged, rFile])
  useEffect(() => { if (!ledgerFile && rows.data?.length) setLedgerFile(rows.data[0].fileNo) }, [rows.data, ledgerFile])

  const movements = useApi(() => ledgerFile ? api.stock.movements(ledgerFile) : Promise.resolve([]), [ledgerFile])

  const q = Number(bulk), b = Number(bags)
  const loss = q - b * bagKg / 1000
  const t = Number(torn), r = Number(rebag)

  const closeBagging = async () => {
    try {
      const res = await api.stock.closeBagging(bFile)
      toast(`${bFile}: bagging closed at ${f2(res.receivedMt)} MT received. Final invoice is ready in Billing.`)
      changed()
    } catch (e) {
      if (e instanceof ApiError && e.code === 'bulk_remaining') {
        if (window.confirm(e.message)) {
          await run(() => api.stock.closeBagging(bFile, true), x => `${bFile}: bagging closed at ${f2(x.receivedMt)} MT received. Final invoice is ready in Billing.`)
        }
      } else toast(e instanceof Error ? e.message : String(e), true)
    }
  }

  return (
    <>
      <PageHeader title="Stock control" sub="Receipt, bagging, rebagging and dispatch for each file, reconciled from the stock ledger." />
      <div className="card scroll">
        <Loader data={rows.data} error={rows.error}>
          {list => (
            <table className="stack">
              <thead><tr>
                <th>File no.</th><th className="n">Received MT</th><th className="n">Bulk on hand</th><th className="n">Bags made</th>
                <th className="n">Bags on hand</th><th className="n">Dispatched MT</th><th className="n">Loss MT</th>
                <th className="n">Storage accrued</th><th>Bagging</th><th>Reconciles</th>
              </tr></thead>
              <tbody>
                {list.map(s => (
                  <tr key={s.fileNo}>
                    <td><b>{s.fileNo}</b><br /><span className="calc">{s.client} · {s.product}</span></td>
                    <td className="n">{f2(s.receivedMt)}</td><td className="n">{f2(s.bulkOnHandMt)}</td><td className="n">{f0(s.bagsMade)}</td>
                    <td className="n">{f0(s.bagsOnHand)}</td><td className="n">{f2(s.dispatchedMt)}</td><td className="n">{f2(s.lossMt)}</td>
                    <td className="n">{f2(s.storageAccrued)}<br /><span className="calc">{s.chargeableDays} chargeable days</span></td>
                    <td>{s.baggingClosed ? <Pill tone="ok">Closed</Pill> : s.bagsMade ? <Pill tone="info">In progress</Pill> : <Pill>Not started</Pill>}</td>
                    <td>{s.reconciles ? <Pill tone="ok">Yes</Pill> : <Pill tone="warn">{f2(s.reconDiffMt)} MT</Pill>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Loader>
        <p className="note">Check: received = dispatched + stock on hand + approved handling loss. Storage accrues daily on the closing balance after {tariff.data?.freeDays ?? 21} free days.</p>
      </div>

      <div className="grid g2 mt">
        {(can('PostBagging') || can('CloseBagging')) && <div className="card">
          <h3>Record bagging shift</h3>
          <div className="row"><div>
            <label htmlFor="bl">File no.</label>
            <select id="bl" value={bFile} onChange={e => setBFile(e.target.value)}>
              {openFiles.length === 0 && <option value="">No file open for bagging</option>}
              {openFiles.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.client} · {f.product} · {f2(f.bulkOnHandMt)} MT bulk</option>)}
            </select>
          </div></div>
          <div className="row" style={{ marginTop: 10 }}>
            <div><label htmlFor="bq">Bulk issued to line (MT)</label><input id="bq" type="number" min="0" step="0.01" value={bulk} onChange={e => setBulk(e.target.value)} /></div>
            <div><label htmlFor="bb">Bags produced</label><input id="bb" type="number" min="0" value={bags} onChange={e => setBags(e.target.value)} /></div>
          </div>
          <p className="calc">{q > 0 && `Expected ${f0(q * 1000 / bagKg)} bags · handling loss ${f2(loss)} MT (${f2(loss / q * 100)}%)`}</p>
          <div className="row">
            {can('PostBagging') && <button disabled={!bFile || busy} onClick={() => run(() => api.stock.bagging(bFile, q, b), `Bagging posted to ${bFile}`)}>Post bagging shift</button>}
            {can('CloseBagging') && <button className="co" disabled={!bFile || busy} onClick={closeBagging}>Close bagging for file</button>}
          </div>
          <p className="note">Closing bagging (supervisor) confirms the actual received quantity and releases the final ({100 - (tariff.data?.advancePct ?? 60)}%) invoice.</p>
        </div>}

        {can('PostRebagging') && <div className="card">
          <h3>Record rebagging</h3>
          <div className="row"><div>
            <label htmlFor="rl">File no.</label>
            <select id="rl" value={rFile} onChange={e => setRFile(e.target.value)}>
              {bagged.length === 0 && <option value="">No bagged stock</option>}
              {bagged.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.client} · {f0(f.bagsOnHand)} bags</option>)}
            </select>
          </div></div>
          <div className="row" style={{ marginTop: 10 }}>
            <div><label htmlFor="rt">Torn / short bags found</label><input id="rt" type="number" min="0" value={torn} onChange={e => setTorn(e.target.value)} /></div>
            <div><label htmlFor="rr">Bags rebagged</label><input id="rr" type="number" min="0" value={rebag} onChange={e => setRebag(e.target.value)} /></div>
          </div>
          <p className="calc">{r <= t ? `${t - r} bags not recovered = ${f2((t - r) * bagKg / 1000)} MT handling loss` : 'Rebagged cannot exceed torn bags'}</p>
          <div className="row" style={{ marginTop: 12 }}>
            <button disabled={!rFile || busy || r > t}
              onClick={() => run(() => api.stock.rebagging(rFile, t, r), `Rebagging posted: ${r} bags recovered, ${f2((t - r) * bagKg / 1000)} MT written off`)}>
              Post rebagging
            </button>
          </div>
        </div>}
      </div>

      <div className="card mt">
        <div className="row between">
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Stock ledger</h3>
          <div style={{ flex: '0 1 280px' }}>
            <label htmlFor="lf" className="sr">File</label>
            <select id="lf" value={ledgerFile} onChange={e => setLedgerFile(e.target.value)}>
              {(rows.data ?? []).map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.client}</option>)}
            </select>
          </div>
        </div>
        <div className="scroll" style={{ marginTop: 10, maxHeight: 420, overflowY: 'auto' }}>
          <table className="stack">
            <thead><tr><th>Date</th><th>Movement</th><th>Reference</th><th className="n">Received MT</th><th className="n">Bulk to bag</th><th className="n">Bags made</th><th className="n">Bags out</th><th className="n">Loss MT</th><th>By</th></tr></thead>
            <tbody>
              {(movements.data ?? []).map(m => (
                <tr key={m.id}>
                  <td>{day(m.occurredOn)}</td><td>{m.kind}</td><td>{m.reference}{m.releaseOrderNo ? ` · ${m.releaseOrderNo}` : ''}</td>
                  <td className="n">{m.receivedMt ? f2(m.receivedMt) : ''}</td><td className="n">{m.bulkToBagMt ? f2(m.bulkToBagMt) : ''}</td>
                  <td className="n">{m.bagsMade ? f0(m.bagsMade) : m.tornBags ? `−${f0(m.tornBags - m.rebaggedBags)}` : ''}</td>
                  <td className="n">{m.bagsOut ? f0(m.bagsOut) : ''}</td><td className="n">{m.lossMt ? f2(m.lossMt) : ''}</td><td>{m.recordedBy}</td>
                </tr>
              ))}
              {movements.data?.length === 0 && <tr><td colSpan={9}>No movements yet.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}
