import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api, ApiError } from '../api/client'
import type { BagSizeOption, BaggingEntry, BaggingShift } from '../api/types'
import { useApp } from '../components/AppContext'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2, stamp } from '../lib/format'

export default function StockPage() {
  const rows = useApi(api.stock.list)
  const { can } = useAuth()

  return (
    <>
      <PageHeader title="Stock control" sub={<>Bagging is entered per shift and bag size, and posted to stock only when a second user approves it. The stock position and the stock ledger are under <Link to="/reports">Reports</Link>.</>} />
      <PendingBagging />
      <div className="grid g2 mt">
        {can('PostBagging') && <PostBagging rows={rows.data ?? []} />}
        <OpenFiles rows={rows.data} error={rows.error} />
      </div>
    </>
  )
}

type Rows = Awaited<ReturnType<typeof api.stock.list>>

/** Maker-checker queue: entries wait here until a different user approves or rejects them. */
function PendingBagging() {
  const entries = useApi(() => api.stock.baggingEntries('Pending'))
  const { run, busy } = useAction()
  const { me, can } = useAuth()
  const [reasons, setReasons] = useState<Record<number, string>>({})
  const mayApprove = can('ApproveBagging')

  const reject = (e: BaggingEntry, own: boolean) => {
    const reason = (reasons[e.id] ?? '').trim()
    if (!own && !reason) return void run(() => Promise.reject(new Error('Enter a reason for rejecting')))
    void run(() => api.stock.rejectBagging(e.id, reason), own ? `Bagging entry on ${e.fileNo} withdrawn` : `Bagging entry on ${e.fileNo} rejected`)
  }

  return (
    <div className="card">
      <h3>Bagging awaiting approval</h3>
      <Loader data={entries.data} error={entries.error}>
        {list => list.length === 0 ? <p className="calc" style={{ margin: 0 }}>Nothing waiting. New bagging entries appear here until a second user approves them.</p> : (
          <div className="scroll">
            <table className="stack">
              <thead><tr><th>File no.</th><th>Date / shift</th><th>Bag size</th><th className="n">Bulk issued MT</th><th className="n">Bags</th><th className="n">Loss MT</th><th>Entered by</th><th /></tr></thead>
              <tbody>
                {list.map(e => {
                  const own = e.requestedById === me?.id
                  return (
                    <tr key={e.id}>
                      <td><b>{e.fileNo}</b><br /><span className="calc">{e.vessel} · {e.client}</span></td>
                      <td className="nw">{day(e.occurredOn)}<br /><span className="calc">{e.shift} shift</span></td>
                      <td>{e.bagSize}</td>
                      <td className="n">{f2(e.bulkMt)}</td><td className="n">{f0(e.bags)}</td>
                      <td className="n">{f2(e.lossMt)}<br /><span className="calc">{e.bulkMt ? f2(e.lossMt / e.bulkMt * 100) : '0.00'}%</span></td>
                      <td>{e.requestedBy}<br /><span className="calc">{stamp(e.requestedAt)}</span></td>
                      <td style={{ minWidth: 260 }}>
                        {own ? (
                          <div className="row" style={{ alignItems: 'center' }}>
                            <span className="calc none">Waiting for another user to approve.</span>
                            <button className="gh none" disabled={busy} onClick={() => reject(e, true)}>Withdraw</button>
                          </div>
                        ) : mayApprove ? (
                          <div className="row" style={{ alignItems: 'center' }}>
                            <button className="co none" disabled={busy} onClick={() => run(() => api.stock.approveBagging(e.id), `Bagging approved: ${f0(e.bags)} × ${e.bagSize} posted to ${e.fileNo}`)}>Approve</button>
                            <div><input aria-label={`Reason to reject entry on ${e.fileNo}`} placeholder="Reason to reject" value={reasons[e.id] ?? ''} onChange={x => setReasons(r => ({ ...r, [e.id]: x.target.value }))} /></div>
                            <button className="gh none" disabled={busy} onClick={() => reject(e, false)}>Reject</button>
                          </div>
                        ) : <span className="calc">Waiting for a supervisor or manager.</span>}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Loader>
    </div>
  )
}

function PostBagging({ rows }: { rows: Rows }) {
  const lookups = useApi(api.lookups)
  const { run, busy } = useAction()
  const sizes = lookups.data?.bagSizes ?? []
  const openFiles = rows.filter(r => r.receivedMt > 0 && !r.baggingClosed)

  const [bFile, setBFile] = useState('')
  const [bSize, setBSize] = useState(0)
  const [shift, setShift] = useState<BaggingShift>(() => { const h = new Date().getHours(); return h >= 6 && h < 18 ? 'Day' : 'Night' })
  const [bulk, setBulk] = useState('500')
  const [bags, setBags] = useState('')

  useEffect(() => { if (!openFiles.some(f => f.fileNo === bFile)) setBFile(openFiles[0]?.fileNo ?? '') }, [openFiles, bFile])
  // Bag size defaults to the file's tariff setting when the file changes (or to the first active size).
  const bRow = openFiles.find(f => f.fileNo === bFile)
  useEffect(() => {
    if (!bRow || !sizes.length) return
    setBSize(sizes.some(s => s.id === bRow.defaultBagSizeId) ? bRow.defaultBagSizeId : sizes[0].id)
  }, [bRow?.fileNo, sizes.length]) // eslint-disable-line react-hooks/exhaustive-deps

  const size: BagSizeOption | undefined = sizes.find(s => s.id === bSize)
  const free = bRow ? bRow.bulkOnHandMt - bRow.pendingBaggingMt : 0
  const q = Number(bulk)
  const expected = size && q > 0 ? Math.floor(q * 1000 / size.kg) : 0
  // An empty "bags produced" means the expected count shown in the box.
  const b = bags.trim() === '' ? expected : Number(bags)
  const loss = size ? q - b * size.kg / 1000 : 0
  const blocked = !bFile ? 'No file has cargo in the warehouse. Accept inbound tickets on the Weighbridge page first.'
    : !size ? 'Choose a bag size.'
    : !(q > 0) ? 'Enter the bulk issued to the line.'
    : q > free + 1e-6 ? `Only ${f2(free)} MT bulk is free on ${bFile}${bRow?.pendingBaggingMt ? ` (${f2(bRow.pendingBaggingMt)} MT is in entries awaiting approval)` : ''}.`
    : !(b > 0) ? 'Enter the bags produced.'
    : loss < 0 ? `${f0(b)} bags of ${size.name} weigh more than the bulk issued. Check the bag size.`
    : ''

  const submit = async () => {
    if (await run(() => api.stock.bagging(bFile, bSize, shift, q, b), `${shift} shift bagging on ${bFile} sent for approval: ${f0(b)} × ${size?.name}`)) setBags('')
  }

  return (
    <div className="card">
      <h3>Post bagging</h3>
      <div className="row"><div>
        <label htmlFor="bl">File no.</label>
        <select id="bl" value={bFile} onChange={e => setBFile(e.target.value)}>
          {openFiles.length === 0 && <option value="">No file open for bagging</option>}
          {openFiles.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client} · {f2(f.bulkOnHandMt - f.pendingBaggingMt)} MT bulk free</option>)}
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
        <div><label htmlFor="bb">Bags produced</label><input id="bb" type="number" min="0" value={bags} placeholder={expected ? String(expected) : ''} onChange={e => setBags(e.target.value)} /></div>
      </div>
      <p className="calc">{size && q > 0 && `Expected ${f0(expected)} bags of ${size.name}${b > 0 ? ` · posting ${f0(b)} bags · handling loss ${f2(loss)} MT (${f2(loss / q * 100)}%)` : ''}`}</p>
      <div className="row" style={{ alignItems: 'center' }}>
        <button className="co none" disabled={!!blocked || busy} onClick={() => void submit()}>Post Bagging</button>
        {blocked && <span className="calc none">{blocked}</span>}
      </div>
      <p className="note">Leave “Bags produced” empty to post the expected count. The entry goes to <b>Bagging awaiting approval</b> above; stock changes once a supervisor or manager (not the person who entered it) approves it.</p>
    </div>
  )
}

/** Files with cargo in the warehouse and bagging still open, with the supervisor's close action. */
function OpenFiles({ rows, error }: { rows: Rows | undefined; error?: string }) {
  const { run, busy } = useAction()
  const { toast, changed } = useApp()
  const { can } = useAuth()

  const closeBagging = async (fileNo: string) => {
    if (!window.confirm(`Close bagging for ${fileNo}? This confirms the received quantity and releases the final invoice.`)) return
    try {
      const res = await api.stock.closeBagging(fileNo)
      toast(`${fileNo}: bagging closed at ${f2(res.receivedMt)} MT received. Final invoice can now be requested in Billing.`)
      changed()
    } catch (e) {
      if (e instanceof ApiError && e.code === 'bulk_remaining') {
        if (window.confirm(e.message)) await run(() => api.stock.closeBagging(fileNo, true), x => `${fileNo}: bagging closed at ${f2(x.receivedMt)} MT received. Final invoice can now be requested in Billing.`)
      } else toast(e instanceof Error ? e.message : String(e), true)
    }
  }

  return (
    <div className="card">
      <h3>Files open for bagging</h3>
      <Loader data={rows} error={error}>
        {list => {
          const open = list.filter(r => r.receivedMt > 0 && !r.baggingClosed)
          return open.length === 0 ? <p className="calc">No file has cargo waiting to be bagged.</p> : (
            <div className="scroll">
              <table className="stack">
                <thead><tr><th>File no.</th><th className="n">Bulk on hand</th><th className="n">Bags on hand</th><th>Awaiting approval</th>{can('CloseBagging') && <th />}</tr></thead>
                <tbody>
                  {open.map(r => (
                    <tr key={r.fileNo}>
                      <td><b>{r.fileNo}</b><br /><span className="calc">{r.vessel} · {r.client}</span></td>
                      <td className="n">{f2(r.bulkOnHandMt)}</td>
                      <td className="n">{f0(r.bagsOnHand)}</td>
                      <td>{r.pendingBaggingEntries ? <Pill tone="warn">{r.pendingBaggingEntries} · {f2(r.pendingBaggingMt)} MT</Pill> : <span className="calc">—</span>}</td>
                      {can('CloseBagging') && <td><button className="gh nw" disabled={busy || r.pendingBaggingEntries > 0} title={r.pendingBaggingEntries ? 'Approve or reject the pending bagging first' : undefined} onClick={() => void closeBagging(r.fileNo)}>Close bagging</button></td>}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )
        }}
      </Loader>
      <p className="note">A supervisor closes bagging once a file is finished. Files with bagging awaiting approval cannot be closed.</p>
    </div>
  )
}
