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
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [open, setOpen] = useState<string | null>(null)
  const [reasons, setReasons] = useState<Record<string, string>>({})
  const { run, busy } = useAction()
  const { can } = useAuth()

  const summary = useApi(api.weighbridge.summary)
  const tickets = useApi(() => api.weighbridge.tickets(dir, filter === 'All' ? undefined : filter), [dir, filter])

  const OUT = dir === 'Out'
  const canAct = can(OUT ? 'ConfirmOutbound' : 'ConfirmInbound')
  const list = tickets.data ?? []
  const selectable = canAct ? list.filter(t => t.status === 'Pending' && !t.needsVarianceApproval) : []
  const sel = selectable.filter(t => selected.has(t.ticketNo))
  const selMt = sel.reduce((a, t) => a + t.netMt, 0)
  const selBags = sel.reduce((a, t) => a + (t.bags ?? 0), 0)
  const allOn = selectable.length > 0 && selectable.every(t => selected.has(t.ticketNo))

  const toggle = (no: string, on: boolean) => setSelected(s => { const n = new Set(s); if (on) n.add(no); else n.delete(no); return n })
  const switchDir = (d: TicketDirection) => { setDir(d); setSelected(new Set()); setOpen(null) }

  const confirm = async () => {
    const r = await run(() => api.weighbridge.confirm(sel.map(t => t.ticketNo)),
      r => OUT ? `${r.confirmed} dispatch ticket(s) confirmed: ${f0(r.bagsDispatched)} bags out of stock`
               : `${r.confirmed} ticket(s) confirmed: ${f2(r.receivedMt)} MT added to stock`)
    if (r) setSelected(new Set())
  }
  const reject = async (t: Ticket) => {
    const reason = (reasons[t.ticketNo] ?? '').trim()
    if (!reason) return void run(() => Promise.reject(new Error('Enter a reason')))
    if (await run(() => api.weighbridge.reject(t.ticketNo, reason), `${t.ticketNo} rejected`)) { setOpen(null); toggle(t.ticketNo, false) }
  }

  const s = summary.data
  const cols = OUT ? 13 : 10

  return (
    <>
      <PageHeader title="Weighbridge tickets" sub="Tickets arrive from the weighbridge system through the API. Stock only moves when a user confirms the ticket." />
      <div className="grid g4">
        <Kpi live value="● Connected" label={`Weighbridge API · last ticket ${stamp(s?.lastTicketAt)}`} />
        <Kpi hot={!!s?.pendingIn} value={s?.pendingIn ?? '…'} label="Inbound tickets to confirm" />
        <Kpi hot={!!s?.pendingOut} value={s?.pendingOut ?? '…'} label="Outbound tickets to confirm" />
        <Kpi value={s?.confirmedToday ?? '…'} label="Confirmed today" />
      </div>

      <div className="card mt">
        <div className="row between">
          <div className="row" style={{ flex: '1 1 auto', gap: 6 }} role="tablist">
            <button style={{ flex: '1 1 auto' }} className={OUT ? 'gh' : ''} role="tab" aria-selected={!OUT} onClick={() => switchDir('In')}>Inbound tickets ({s?.pendingIn ?? 0})</button>
            <button style={{ flex: '1 1 auto' }} className={OUT ? '' : 'gh'} role="tab" aria-selected={OUT} onClick={() => switchDir('Out')}>Outbound tickets ({s?.pendingOut ?? 0})</button>
          </div>
          <div className="row" style={{ flex: '1 1 auto', gap: 6, justifyContent: 'flex-end' }}>
            <div style={{ flex: '0 1 240px' }}>
              <label htmlFor="wf" className="sr">Show</label>
              <select id="wf" value={filter} onChange={e => { setFilter(e.target.value as Filter); setSelected(new Set()) }}>
                <option value="Pending">Pending confirmation</option>
                <option value="Confirmed">Confirmed</option>
                <option value="Rejected">Rejected</option>
                <option value="All">All tickets</option>
              </select>
            </div>
            {can('SimulateTickets') && (
              <button className="gh none" disabled={busy}
                onClick={() => run(() => api.weighbridge.simulate(dir), t => `New ${OUT ? 'outbound' : 'inbound'} ticket ${t.ticketNo} received from the weighbridge`)}>
                Simulate ticket from API
              </button>
            )}
          </div>
        </div>
        <p className="calc" style={{ margin: '12px 0 0' }}>
          {OUT ? 'Outbound: confirm to deduct bags from stock and release the truck. Tickets outside tolerance need supervisor approval first.'
               : "Inbound: confirm to add the net weight to the file's stock."} Click a ticket number to see the API payload and actions.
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
                    <th>Ticket</th><th>Time</th><th>Truck / driver</th><th>File no.</th>
                    {OUT && <><th>Release order</th><th className="n">Bags</th><th className="n">Expected MT</th></>}
                    <th className="n">Gross t</th><th className="n">Tare t</th><th className="n">Net MT</th>
                    {OUT && <th className="n">Variance</th>}
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {list.length === 0 && <tr><td colSpan={cols}>No {filter === 'All' ? '' : filter.toLowerCase()} {OUT ? 'outbound' : 'inbound'} tickets.</td></tr>}
                  {list.map(t => {
                    const v = t.variancePct ?? 0
                    return (
                      <Fragment key={t.ticketNo}>
                        <tr>
                          <td>{t.status === 'Pending' && canAct && (
                            <input type="checkbox" aria-label={`Select ${t.ticketNo}`} checked={selected.has(t.ticketNo)}
                              disabled={t.needsVarianceApproval} onChange={e => toggle(t.ticketNo, e.target.checked)} />)}
                          </td>
                          <td className="nw"><button className="link" onClick={() => setOpen(open === t.ticketNo ? null : t.ticketNo)} aria-expanded={open === t.ticketNo}>{t.ticketNo}</button><br /><span className="calc mono">{t.apiRef}</span></td>
                          <td className="nw">{stamp(t.weighedAt)}</td>
                          <td>{t.truck}<br /><span className="calc">{t.driver}</span></td>
                          <td className="nw">{t.fileNo}<br /><span className="calc">{t.client}</span></td>
                          {OUT && <><td className="nw">{t.releaseOrderNo}</td><td className="n">{f0(t.bags ?? 0)}</td><td className="n">{f2(t.expectedMt ?? 0)}</td></>}
                          <td className="n">{f2(t.grossT)}</td><td className="n">{f2(t.tareT)}</td><td className="n"><b>{f2(t.netMt)}</b></td>
                          {OUT && <td className="n" style={{ color: Math.abs(v) > (s?.tolerancePct ?? 0.5) ? 'var(--coral)' : undefined }}>{signed(v)}%</td>}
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
                                    vehicle: t.truck, driver: t.driver, fileNo: t.fileNo, blNos: t.blNos, releaseOrder: t.releaseOrderNo,
                                    bags: t.bags, grossKg: Math.round(t.grossT * 1000), tareKg: Math.round(t.tareT * 1000),
                                    netKg: Math.round(t.netMt * 1000), weighedAt: t.weighedAt,
                                  }, null, 1)}</pre>
                                </div>
                                <div>
                                  <b>Actions</b>
                                  {t.needsVarianceApproval && (
                                    <>
                                      <p className="calc">Net weight is {f2(v)}% from the release order (tolerance ±{s?.tolerancePct}%). A supervisor must approve the variance before dispatch can be confirmed.</p>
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
            <b>{sel.length}</b> selected · <span className="mono">{f2(selMt)} MT</span>
            {OUT && <> · <span className="mono">{f0(selBags)} bags</span></>}
          </div>
          {canAct
            ? <button className="co none" disabled={!sel.length || busy} onClick={confirm}>{OUT ? 'Confirm dispatch' : 'Confirm into stock'} ({sel.length})</button>
            : <span className="calc none">View only: your role does not confirm {OUT ? 'outbound' : 'inbound'} tickets.</span>}
        </div>
      </div>
      <p className="note">
        The weighbridge system posts each completed weighing to <span className="mono">POST /api/weighbridge/tickets</span> with an
        <span className="mono"> X-Api-Key</span> header; duplicates are rejected by ticket number. The simulate button stands in for that feed.
      </p>
    </>
  )
}
