import { useEffect, useState } from 'react'
import { api, ApiError } from '../api/client'
import type { BagLine, BagSizeOption, BaggingShift, StockRow } from '../api/types'
import { useApp } from '../components/AppContext'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2 } from '../lib/format'

const bagsText = (lines: BagLine[]) => lines.length === 0 ? '—' : lines.map(l => `${f0(l.onHand)} × ${l.bagSize}`).join(', ')

export default function StockPage() {
  const rows = useApi(api.stock.list)
  const lookups = useApi(api.lookups)
  const { run, busy } = useAction()
  const { toast, changed } = useApp()
  const { can } = useAuth()
  const sizes = lookups.data?.bagSizes ?? []

  const openFiles = (rows.data ?? []).filter(r => r.receivedMt > 0 && !r.baggingClosed)
  const bagged = (rows.data ?? []).filter(r => r.bagsOnHand > 0)

  const [bFile, setBFile] = useState('')
  const [bSize, setBSize] = useState(0)
  const [shift, setShift] = useState<BaggingShift>(() => { const h = new Date().getHours(); return h >= 6 && h < 18 ? 'Day' : 'Night' })
  const [bulk, setBulk] = useState('500')
  const [bags, setBags] = useState('')
  const [rFile, setRFile] = useState('')
  const [rSize, setRSize] = useState(0)
  const [torn, setTorn] = useState('40')
  const [rebag, setRebag] = useState('38')
  const [ledgerFile, setLedgerFile] = useState('')

  useEffect(() => { if (!openFiles.some(f => f.fileNo === bFile)) setBFile(openFiles[0]?.fileNo ?? '') }, [openFiles, bFile])
  useEffect(() => { if (!bagged.some(f => f.fileNo === rFile)) setRFile(bagged[0]?.fileNo ?? '') }, [bagged, rFile])
  useEffect(() => { if (!ledgerFile && rows.data?.length) setLedgerFile(rows.data[0].fileNo) }, [rows.data, ledgerFile])

  // Bag size defaults to the file's tariff setting when the file changes.
  const bRow = openFiles.find(f => f.fileNo === bFile)
  useEffect(() => { if (bRow) setBSize(bRow.defaultBagSizeId) }, [bRow?.fileNo]) // eslint-disable-line react-hooks/exhaustive-deps
  const rRow = bagged.find(f => f.fileNo === rFile)
  useEffect(() => { if (rRow && !rRow.bags.some(b => b.bagSizeId === rSize)) setRSize(rRow.bags.find(b => b.onHand > 0)?.bagSizeId ?? 0) }, [rRow, rSize])

  const movements = useApi(() => ledgerFile ? api.stock.movements(ledgerFile) : Promise.resolve([]), [ledgerFile])

  const size: BagSizeOption | undefined = sizes.find(s => s.id === bSize)
  const q = Number(bulk), b = Number(bags)
  const expected = size && q > 0 ? q * 1000 / size.kg : 0
  const loss = size ? q - b * size.kg / 1000 : 0
  const t = Number(torn), r = Number(rebag)
  const rKg = sizes.find(s => s.id === rSize)?.kg ?? 0
  const rHave = rRow?.bags.find(x => x.bagSizeId === rSize)?.onHand ?? 0

  const closeBagging = async (bFile: string) => {
    if (!window.confirm(`Close bagging for ${bFile}? This confirms the received quantity and releases the final invoice.`)) return
    try {
      const res = await api.stock.closeBagging(bFile)
      toast(`${bFile}: bagging closed at ${f2(res.receivedMt)} MT received. Final invoice is ready in Billing.`)
      changed()
    } catch (e) {
      if (e instanceof ApiError && e.code === 'bulk_remaining') {
        if (window.confirm(e.message)) await run(() => api.stock.closeBagging(bFile, true), x => `${bFile}: bagging closed at ${f2(x.receivedMt)} MT received. Final invoice is ready in Billing.`)
      } else toast(e instanceof Error ? e.message : String(e), true)
    }
  }

  return (
    <>
      <PageHeader title="Stock control" sub="Receipt, bagging, rebagging and dispatch for each file, by bag size, reconciled from the stock ledger." />
      <div className="card scroll">
        <Loader data={rows.data} error={rows.error}>
          {list => (
            <table className="stack">
              <thead><tr>
                <th>File no.</th><th className="n">Received MT</th><th className="n">Bulk on hand</th><th>Bags on hand</th>
                <th className="n">Bagged MT</th><th className="n">Dispatched MT</th><th className="n">Loss MT</th>
                <th className="n">Storage accrued</th><th>Bagging</th><th>Reconciles</th>{can('CloseBagging') && <th />}
              </tr></thead>
              <tbody>
                {list.map((s: StockRow) => (
                  <tr key={s.fileNo}>
                    <td><b>{s.fileNo}</b><br /><span className="calc">{s.vessel} · {s.client} · {s.product}</span></td>
                    <td className="n">{f2(s.receivedMt)}</td><td className="n">{f2(s.bulkOnHandMt)}</td>
                    <td>{bagsText(s.bags.filter(l => l.onHand !== 0))}</td>
                    <td className="n">{f2(s.baggedOnHandMt)}</td><td className="n">{f2(s.dispatchedMt)}</td><td className="n">{f2(s.lossMt)}</td>
                    <td className="n">{f2(s.storageAccrued)}<br /><span className="calc">{s.chargeableDays} chargeable days</span></td>
                    <td>{s.baggingClosed ? <Pill tone="ok">Closed</Pill> : s.bagsMade ? <Pill tone="info">In progress</Pill> : <Pill>Not started</Pill>}</td>
                    <td>{s.reconciles ? <Pill tone="ok">Yes</Pill> : <Pill tone="warn">{f2(s.reconDiffMt)} MT</Pill>}</td>
                    {can('CloseBagging') && <td>{!s.baggingClosed && s.receivedMt > 0 && <button className="gh nw" disabled={busy} onClick={() => void closeBagging(s.fileNo)}>Close bagging</button>}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Loader>
        <p className="note">Check: received = dispatched + stock on hand + approved handling loss. Bagged MT = bags on hand × bag weight, per size. Storage accrues daily on the closing balance after each file's free days.</p>
      </div>

      <div className="grid g2 mt">
        {can('PostBagging') && <div className="card">
          <h3>Post bagging</h3>
          <div className="row"><div>
            <label htmlFor="bl">File no.</label>
            <select id="bl" value={bFile} onChange={e => setBFile(e.target.value)}>
              {openFiles.length === 0 && <option value="">No file open for bagging</option>}
              {openFiles.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client} · {f2(f.bulkOnHandMt)} MT bulk</option>)}
            </select>
          </div></div>
          <div className="row" style={{ marginTop: 10 }}>
            <div style={{ flex: '0 1 140px' }}>
              <label htmlFor="bsh">Shift</label>
              <select id="bsh" value={shift} onChange={e => setShift(e.target.value as BaggingShift)}>
                <option value="Day">Day</option>
                <option value="Night">Night</option>
              </select>
            </div>
            <div>
              <label htmlFor="bs">Bag size</label>
              <select id="bs" value={bSize} onChange={e => setBSize(Number(e.target.value))}>
                {sizes.map(s => <option key={s.id} value={s.id}>{s.name}{bRow?.defaultBagSizeId === s.id ? ' (file default)' : ''}</option>)}
              </select>
            </div>
            <div><label htmlFor="bq">Bulk issued to line (MT)</label><input id="bq" type="number" min="0" step="0.01" value={bulk} onChange={e => setBulk(e.target.value)} /></div>
            <div><label htmlFor="bb">Bags produced</label><input id="bb" type="number" min="0" value={bags} placeholder={expected ? f0(Math.floor(expected)) : ''} onChange={e => setBags(e.target.value)} /></div>
          </div>
          <p className="calc">{size && q > 0 && `Expected ${f0(Math.floor(expected))} bags of ${size.name}${b > 0 ? ` · handling loss ${f2(loss)} MT (${f2(loss / q * 100)}%)` : ''}`}</p>
          <div className="row">
            <button className="co" disabled={!bFile || !bSize || !(b > 0) || busy}
              onClick={async () => { if (await run(() => api.stock.bagging(bFile, bSize, shift, q, b), `${shift} shift bagging posted to ${bFile}: ${f0(b)} × ${size?.name}`)) setBags('') }}>Post Bagging</button>
          </div>
          <p className="note">The default bag size comes from the file's tariff. When a file's bagging is finished, a supervisor closes it from the stock table above.</p>
        </div>}

        {can('PostRebagging') && <div className="card">
          <h3>Record rebagging</h3>
          <div className="row">
            <div>
              <label htmlFor="rl">File no.</label>
              <select id="rl" value={rFile} onChange={e => setRFile(e.target.value)}>
                {bagged.length === 0 && <option value="">No bagged stock</option>}
                {bagged.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
              </select>
            </div>
            <div>
              <label htmlFor="rs">Bag size</label>
              <select id="rs" value={rSize} onChange={e => setRSize(Number(e.target.value))}>
                {(rRow?.bags ?? []).filter(x => x.onHand > 0).map(x => <option key={x.bagSizeId} value={x.bagSizeId}>{x.bagSize} · {f0(x.onHand)} in stock</option>)}
              </select>
            </div>
          </div>
          <div className="row" style={{ marginTop: 10 }}>
            <div><label htmlFor="rt">Torn / short bags found</label><input id="rt" type="number" min="0" value={torn} onChange={e => setTorn(e.target.value)} /></div>
            <div><label htmlFor="rr">Bags rebagged</label><input id="rr" type="number" min="0" value={rebag} onChange={e => setRebag(e.target.value)} /></div>
          </div>
          <p className="calc">{r <= t ? `${t - r} bags not recovered = ${f2((t - r) * rKg / 1000)} MT handling loss` : 'Rebagged cannot exceed torn bags'}{t > rHave ? ` · only ${f0(rHave)} in stock` : ''}</p>
          <div className="row" style={{ marginTop: 12 }}>
            <button disabled={!rFile || !rSize || busy || r > t || t > rHave}
              onClick={() => run(() => api.stock.rebagging(rFile, rSize, t, r), `Rebagging posted: ${r} bags recovered, ${f2((t - r) * rKg / 1000)} MT written off`)}>
              Post rebagging
            </button>
          </div>
        </div>}
      </div>

      <div className="card mt">
        <div className="row between">
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Stock ledger</h3>
          <div style={{ flex: '0 1 320px' }}>
            <label htmlFor="lf" className="sr">File</label>
            <select id="lf" value={ledgerFile} onChange={e => setLedgerFile(e.target.value)}>
              {(rows.data ?? []).map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
            </select>
          </div>
        </div>
        <div className="scroll" style={{ marginTop: 10, maxHeight: 420, overflowY: 'auto' }}>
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
