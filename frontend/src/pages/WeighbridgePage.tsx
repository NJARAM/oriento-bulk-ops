import { Fragment, useState } from 'react'
import { api } from '../api/client'
import type { Ticket, TicketDirection, TicketStatus } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Kpi, Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { f0, f2, signed, stamp } from '../lib/format'

type Filter = TicketStatus | 'All'

export default function WeighbridgePage() {
  const [dir, setDir] = useState<TicketDirection>('In')
  const [filter, setFilter] = useState<Filter>('Pending')
  const [vesselId, setVesselId] = useState(0)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [open, setOpen] = useState<string | null>(null)
  const [reasons, setReasons] = useState<Record<string, string>>({})
  const { run, busy } = useAction()
  const { can } = useAuth()

  const summary = useApi(api.weighbridge.summary)
  const lookups = useApi(api.lookups)
  const files = useApi(api.files.list)
  const tickets = useApi(() => api.weighbridge.tickets(dir, filter === 'All' ? undefined : filter, vesselId || undefined), [dir, filter, vesselId])

  const OUT = dir === 'Out'
  const canAct = can(OUT ? 'ConfirmOutbound' : 'ConfirmInbound')
  const list = tickets.data ?? []
  const vessel = lookups.data?.vessels.find(v => v.id === vesselId)
  // Confirmation is per vessel: tickets are selectable only once a vessel is chosen.
  const selectable = canAct && vesselId ? list.filter(t => t.status === 'Pending' && !t.needsVarianceApproval) : []
  const sel = selectable.filter(t => selected.has(t.ticketNo))
  const selMt = sel.reduce((a, t) => a + t.netMt, 0)
  const selBags = sel.reduce((a, t) => a + (t.bags ?? 0), 0)
  const allOn = selectable.length > 0 && selectable.every(t => selected.has(t.ticketNo))

  const toggle = (no: string, on: boolean) => setSelected(s => { const n = new Set(s); if (on) n.add(no); else n.delete(no); return n })
  const reset = () => { setSelected(new Set()); setOpen(null) }

  const confirm = async () => {
    const r = await run(() => api.weighbridge.confirm(sel.map(t => t.ticketNo), vesselId),
      r => OUT ? `${vessel?.name}: ${r.confirmed} dispatch ticket(s) confirmed, ${f0(r.bagsDispatched)} bags out of stock`
               : `${vessel?.name}: ${r.confirmed} ticket(s) confirmed, ${f2(r.receivedMt)} MT added to stock`)
    if (r) setSelected(new Set())
  }
  const reject = async (t: Ticket) => {
    const reason = (reasons[t.ticketNo] ?? '').trim()
    if (!reason) return void run(() => Promise.reject(new Error('Enter a reason')))
    if (await run(() => api.weighbridge.reject(t.ticketNo, reason), `${t.ticketNo} rejected`)) { setOpen(null); toggle(t.ticketNo, false) }
  }

  const s = summary.data
  const cols = (OUT ? 13 : 10) + (vesselId ? 0 : 1)

  return (
    <>
      <PageHeader title="Weighbridge tickets" sub="Tickets arrive from the weighbridge system through the API. Stock only moves when a user confirms the tickets for a vessel." />
      <div className="grid g4">
        <Kpi live value="● Connected" label={`Weighbridge API · last ticket ${stamp(s?.lastTicketAt)}`} />
        <Kpi hot={!!s?.pendingIn} value={s?.pendingIn ?? '…'} label="Inbound tickets to confirm" />
        <Kpi hot={!!s?.pendingOut} value={s?.pendingOut ?? '…'} label="Outbound tickets to confirm" />
        <Kpi value={s?.confirmedToday ?? '…'} label="Confirmed today" />
      </div>

      <div className="card mt">
        <div className="row">
          <div style={{ flex: '2 1 280px' }}>
            <label htmlFor="wv">Vessel</label>
            <select id="wv" value={vesselId} onChange={e => { setVesselId(Number(e.target.value)); reset() }}>
              <option value={0}>All vessels (view only)</option>
              {(lookups.data?.vessels ?? []).map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
            </select>
          </div>
          <div style={{ flex: '1 1 200px' }}>
            <label htmlFor="wf">Show</label>
            <select id="wf" value={filter} onChange={e => { setFilter(e.target.value as Filter); setSelected(new Set()) }}>
              <option value="Pending">Pending confirmation</option>
              <option value="Confirmed">Confirmed</option>
              <option value="Rejected">Rejected</option>
              <option value="All">All tickets</option>
            </select>
          </div>
        </div>
        <div className="row" style={{ gap: 6, marginTop: 12 }} role="tablist">
          <button style={{ flex: '1 1 auto' }} className={OUT ? 'gh' : ''} role="tab" aria-selected={!OUT} onClick={() => { setDir('In'); reset() }}>Inbound tickets ({s?.pendingIn ?? 0})</button>
          <button style={{ flex: '1 1 auto' }} className={OUT ? '' : 'gh'} role="tab" aria-selected={OUT} onClick={() => { setDir('Out'); reset() }}>Outbound tickets ({s?.pendingOut ?? 0})</button>
        </div>
        <p className="calc" style={{ margin: '12px 0 0' }}>
          {!vesselId ? <b>Choose a vessel to confirm its tickets. </b> : null}
          {OUT ? 'Outbound: confirming deducts bags of the stated size from stock. Tickets outside the file’s tolerance need supervisor approval first.'
               : "Inbound: confirming adds the net weight to the file's stock."} Click a ticket number for the API payload and actions.
        </p>

        <div className="scroll" style={{ marginTop: 8 }}>
          <Loader data={tickets.data} error={tickets.error}>
            {() => (
              <table className="stack">
                <thead>
                  <tr>
                    <th style={{ width: 44 }}>
                      <input type="checkbox" aria-label="Select all pending" checked={allOn} disabled={!selectable.length}
                        onChange={e => setSelected(e.target.checked ? new Set(selectable.map(t => t.ticketNo)) : new Set())} />
                    </th>
                    <th>Ticket</th><th>Time</th>{!vesselId && <th>Vessel</th>}<th>Truck / driver</th><th>File no.</th>
                    {OUT && <><th>Bag size</th><th className="n">Bags</th><th className="n">Expected MT</th></>}
                    <th className="n">Gross t</th><th className="n">Tare t</th><th className="n">Net MT</th>
                    {OUT && <th className="n">Variance</th>}
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {list.length === 0 && <tr><td colSpan={cols}>No {filter === 'All' ? '' : filter.toLowerCase()} {OUT ? 'outbound' : 'inbound'} tickets{vessel ? ` for ${vessel.name}` : ''}.</td></tr>}
                  {list.map(t => {
                    const v = t.variancePct ?? 0
                    return (
                      <Fragment key={t.ticketNo}>
                        <tr>
                          <td>{t.status === 'Pending' && canAct && vesselId > 0 && (
                            <input type="checkbox" aria-label={`Select ${t.ticketNo}`} checked={selected.has(t.ticketNo)}
                              disabled={t.needsVarianceApproval} onChange={e => toggle(t.ticketNo, e.target.checked)} />)}
                          </td>
                          <td className="nw"><button className="link" onClick={() => setOpen(open === t.ticketNo ? null : t.ticketNo)} aria-expanded={open === t.ticketNo}>{t.ticketNo}</button><br /><span className="calc mono">{t.apiRef}</span></td>
                          <td className="nw">{stamp(t.weighedAt)}</td>
                          {!vesselId && <td className="nw">{t.vessel}</td>}
                          <td>{t.truck}<br /><span className="calc">{t.driver}</span></td>
                          <td className="nw">{t.fileNo}<br /><span className="calc">{t.client}</span></td>
                          {OUT && <><td className="nw">{t.bagSize ?? '—'}</td><td className="n">{f0(t.bags ?? 0)}</td><td className="n">{f2(t.expectedMt ?? 0)}</td></>}
                          <td className="n">{f2(t.grossT)}</td><td className="n">{f2(t.tareT)}</td><td className="n"><b>{f2(t.netMt)}</b></td>
                          {OUT && <td className="n" style={{ color: Math.abs(v) > t.tolerancePct ? 'var(--coral)' : undefined }}>{signed(v)}%</td>}
                          <td>
                            {t.status === 'Confirmed' && <><Pill tone="ok">Confirmed</Pill><br /><span className="calc">{t.confirmedBy}</span></>}
                            {t.status === 'Rejected' && <><Pill>Rejected</Pill><br /><span className="calc">{t.rejectReason}</span></>}
                            {t.status === 'Pending' && (t.needsVarianceApproval ? <Pill tone="warn">Variance: review</Pill> : <Pill tone="info">Pending</Pill>)}
                          </td>
                        </tr>
                        {open === t.ticketNo && (
                          <tr className="detail">
                            <td />
                            <td colSpan={cols - 1}>
                              <div className="grid g2" style={{ padding: '6px 0' }}>
                                <div>
                                  <b>Payload received from weighbridge API</b>
                                  <pre className="mono payload">{JSON.stringify({
                                    ticketNo: t.ticketNo, apiRef: t.apiRef, direction: t.direction === 'In' ? 'INBOUND' : 'OUTBOUND',
                                    vehicle: t.truck, driver: t.driver, fileNo: t.fileNo, vessel: t.vessel, blNos: t.blNos,
                                    bags: t.bags, bagSize: t.bagSize, grossKg: Math.round(t.grossT * 1000), tareKg: Math.round(t.tareT * 1000),
                                    netKg: Math.round(t.netMt * 1000), weighedAt: t.weighedAt,
                                  }, null, 1)}</pre>
                                </div>
                                <div>
                                  <b>Actions</b>
                                  {t.needsVarianceApproval && (
                                    <>
                                      <p className="calc">Net weight is {f2(v)}% from the expected {f2(t.expectedMt ?? 0)} MT (tolerance ±{t.tolerancePct}% on this file). A supervisor must approve the variance before dispatch can be confirmed.</p>
                                      {can('ApproveVariance')
                                        ? <button className="co" disabled={busy} onClick={() => run(() => api.weighbridge.approveVariance(t.ticketNo), `Variance approved on ${t.ticketNo}`)}>Approve variance</button>
                                        : <p className="calc"><b>Waiting for a supervisor.</b></p>}
                                    </>
                                  )}
                                  {t.varianceApproved && <p className="calc">Variance approved by {t.varianceApprovedBy}.</p>}
                                  {t.status === 'Pending' && canAct && (
                                    <div style={{ marginTop: 10 }}>
                                      <label htmlFor={`rj-${t.ticketNo}`}>Reject with reason</label>
                                      <div className="row">
                                        <div><input id={`rj-${t.ticketNo}`} placeholder="e.g. wrong file number, duplicate ticket"
                                          value={reasons[t.ticketNo] ?? ''} onChange={e => setReasons(r => ({ ...r, [t.ticketNo]: e.target.value }))} /></div>
                                        <button className="gh none" disabled={busy} onClick={() => reject(t)}>Reject</button>
                                      </div>
                                    </div>
                                  )}
                                  {t.status === 'Confirmed' && <p className="calc">Confirmed by {t.confirmedBy} at {stamp(t.confirmedAt)}. {t.direction === 'In' ? 'Net weight added to' : 'Bags deducted from'} {t.fileNo} stock.</p>}
                                </div>
                              </div>
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    )
                  })}
                </tbody>
              </table>
            )}
          </Loader>
        </div>

        <div className="row between" style={{ marginTop: 14 }}>
          <div style={{ flex: '1 1 260px' }}>
            {vessel && <><b>{vessel.name}</b> · </>}<b>{sel.length}</b> selected · <span className="mono">{f2(selMt)} MT</span>
            {OUT && <> · <span className="mono">{f0(selBags)} bags</span></>}
          </div>
          {!canAct
            ? <span className="calc none">View only: your role does not confirm {OUT ? 'outbound' : 'inbound'} tickets.</span>
            : !vesselId
              ? <span className="calc none">Choose a vessel above to confirm.</span>
              : <button className="co none" disabled={!sel.length || busy} onClick={confirm}>{OUT ? 'Confirm dispatch' : 'Confirm into stock'} for {vessel?.name} ({sel.length})</button>}
        </div>
      </div>

      {s?.simulatorEnabled && can('SimulateTickets') && (
        <Simulator dir={dir} files={(files.data ?? []).filter(f => !vesselId || f.vesselId === vesselId)} bagSizes={lookups.data?.bagSizes ?? []}
          onDone={t => { if (t.vesselId && t.vesselId !== vesselId) setVesselId(t.vesselId) }} />
      )}
      <p className="note">
        The weighbridge system posts each completed weighing to <span className="mono">POST /api/weighbridge/tickets</span> with an
        <span className="mono"> X-Api-Key</span> header; outbound tickets carry <span className="mono">bags</span> and <span className="mono">bagSizeKg</span>. Duplicates are rejected by ticket number.
      </p>
    </>
  )
}

/** Creates sample tickets through the same path as the real weighbridge feed, for training and demos. */
function Simulator({ dir, files, bagSizes, onDone }: {
  dir: TicketDirection; files: { fileNo: string; vessel: string; client: string; baggingClosed: boolean }[]
  bagSizes: { id: number; name: string }[]; onDone: (t: Ticket) => void
}) {
  const { run, busy } = useAction()
  const [fileNo, setFileNo] = useState('')
  const [bagSizeId, setBagSizeId] = useState(0)
  const [count, setCount] = useState(1)
  const OUT = dir === 'Out'
  const choices = OUT ? files : files.filter(f => !f.baggingClosed)

  const go = async () => {
    let last: Ticket | undefined
    for (let i = 0; i < count; i++) {
      const t = await run(() => api.weighbridge.simulate(dir, fileNo || undefined, OUT ? bagSizeId || undefined : undefined),
        i === count - 1 ? (x: Ticket) => `${count > 1 ? `${count} sample tickets created, last ` : 'Sample ticket '}${x.ticketNo} · ${x.vessel} · ${x.fileNo}` : undefined)
      if (!t) return
      last = t
    }
    if (last) onDone(last)
  }

  return (
    <div className="card mt">
      <h3>Simulate sample {OUT ? 'outbound' : 'inbound'} tickets</h3>
      <p className="calc" style={{ marginTop: -6 }}>
        For training and testing. {OUT ? 'Each ticket is one truckload (about 30 t) of the chosen bag size, taken from stock on hand.' : 'Each ticket is one truck of bulk, about 28–30 t net.'} Sample tickets are then confirmed or rejected like real ones.
      </p>
      <div className="row">
        <div style={{ flex: '2 1 260px' }}>
          <label htmlFor="sf">File</label>
          <select id="sf" value={fileNo} onChange={e => setFileNo(e.target.value)}>
            <option value="">{OUT ? 'Any file with bags in stock' : 'The vessel discharging now'}</option>
            {choices.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
          </select>
        </div>
        {OUT && (
          <div>
            <label htmlFor="sb">Bag size</label>
            <select id="sb" value={bagSizeId} onChange={e => setBagSizeId(Number(e.target.value))}>
              <option value={0}>Any in stock</option>
              {bagSizes.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}
            </select>
          </div>
        )}
        <div style={{ flex: '0 1 120px' }}>
          <label htmlFor="sc">Tickets</label>
          <input id="sc" type="number" min={1} max={20} value={count} onChange={e => setCount(Math.min(20, Math.max(1, Number(e.target.value) || 1)))} />
        </div>
        <button className="gh none" disabled={busy} onClick={() => void go()}>Create sample ticket{count > 1 ? 's' : ''}</button>
      </div>
    </div>
  )
}
