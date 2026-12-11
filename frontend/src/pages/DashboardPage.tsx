import { useState } from 'react'
import { api } from '../api/client'
import type { FileProgress } from '../api/types'
import { Bar, Kpi, Loader, PageHeader, Pill } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { f0, f2, usdShort } from '../lib/format'

type Show = 'all' | 'full' | 'open'
const SHOW: [Show, string][] = [['all', 'All files'], ['open', 'Still receiving'], ['full', 'Fully received']]
const sum = (rows: FileProgress[], k: 'dischargedMt' | 'manifestMt' | 'bulkOnHandMt' | 'bagsOnHand' | 'baggedOnHandMt' | 'billingReady') => rows.reduce((a, r) => a + r[k], 0)

export default function DashboardPage() {
  const { data, error } = useApi(api.dashboard)
  const [show, setShow] = useState<Show>('all')

  return (
    <>
      <PageHeader title="Discharge and stock, live" sub="Every figure comes from weighbridge tickets and warehouse transactions." />
      <Loader data={data} error={error}>
        {d => {
          const rows = d.progress.filter(p => show === 'all' || (show === 'full') === p.fullyReceived)
          const count = (s: Show) => d.progress.filter(p => s === 'all' || (s === 'full') === p.fullyReceived).length
          const scope = show === 'all' ? '' : show === 'full' ? ' · fully received files' : ' · files still receiving'
          return (
          <>
            <div className="grid g4">
              <Kpi value={f0(sum(rows, 'dischargedMt'))} label={`MT discharged of ${f0(sum(rows, 'manifestMt'))} MT manifested${scope}`} />
              <Kpi value={f0(sum(rows, 'bulkOnHandMt'))} label={`MT bulk stock on hand${scope}`} />
              <Kpi value={f0(sum(rows, 'bagsOnHand'))} label={`bags in stock · ${f0(sum(rows, 'baggedOnHandMt'))} MT${scope}`} />
              <Kpi value={usdShort(sum(rows, 'billingReady'))} label={`billing ready to raise${scope}`} hot />
            </div>

            <div className="card mt">
              <div className="row between" style={{ alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
                <h3 style={{ margin: 0 }}>Progress by file</h3>
                <div className="filter-seg none" role="group" aria-label="Filter files">
                  {SHOW.map(([k, label]) => (
                    <button key={k} className={show === k ? 'on' : ''} aria-pressed={show === k} onClick={() => setShow(k)}>{label} ({count(k)})</button>
                  ))}
                </div>
              </div>
              {rows.length === 0 && <p className="sub" style={{ marginTop: 14 }}>{show === 'full' ? 'No vessel has been fully received yet.' : 'Every file has been fully received.'}</p>}
              {rows.map(p => {
                const m = p.manifestMt || 1
                return (
                  <div key={p.fileNo} style={{ margin: '14px 0' }}>
                    <div className="row between" style={{ alignItems: 'baseline' }}>
                      <div><b>{p.fileNo}</b> · {p.vessel} · {p.client} · {p.product}{p.fullyReceived && <> <Pill tone="ok">Fully received</Pill></>}</div>
                      <div className="none mono">{f0(p.receivedMt)} / {f0(p.manifestMt)} MT</div>
                    </div>
                    <Bar parts={[
                      { pct: p.dispatchedMt / m * 100, color: 'var(--teal)' },
                      { pct: p.baggedOnHandMt / m * 100, color: 'var(--bronze)' },
                      { pct: p.bulkOnHandMt / m * 100, color: 'var(--gold)' },
                    ]} />
                  </div>
                )
              })}
              <div className="legend">
                <span><i style={{ background: 'var(--teal)' }} />Dispatched</span>
                <span><i style={{ background: 'var(--bronze)' }} />Bagged in stock</span>
                <span><i style={{ background: 'var(--gold)' }} />Bulk in stock</span>
                <span><i style={{ background: 'var(--tint)' }} />Still to receive</span>
              </div>
            </div>

            <div className="grid g2 mt">
              <div className="card">
                <h3>Alerts</h3>
                {d.alerts.length === 0 && <p className="sub">No alerts.</p>}
                {d.alerts.map((a, i) => (
                  <p key={i} style={{ margin: '8px 0' }}>
                    <Pill tone={a.level === 'warn' ? 'warn' : 'info'}>{a.level === 'warn' ? 'Action' : 'Info'}</Pill> {a.message}
                  </p>
                ))}
              </div>
              <div className="card">
                <h3>Latest weighbridge tickets</h3>
                <div className="scroll">
                  <table className="stack">
                    <thead><tr><th>Ticket</th><th>Truck</th><th>File no.</th><th className="n">Net MT</th></tr></thead>
                    <tbody>
                      {d.latestTickets.map(t => (
                        <tr key={t.ticketNo}>
                          <td>{t.ticketNo} <Pill tone={t.status === 'Confirmed' ? 'ok' : t.status === 'Pending' ? 'warn' : undefined}>{t.status}</Pill></td>
                          <td>{t.truck}</td>
                          <td>{t.fileNo}</td>
                          <td className="n">{f2(t.netMt)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          </>
          )
        }}
      </Loader>
    </>
  )
}
