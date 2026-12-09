import { api } from '../api/client'
import { Bar, Kpi, Loader, PageHeader, Pill } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { f0, f2, usdShort } from '../lib/format'

export default function DashboardPage() {
  const { data, error } = useApi(api.dashboard)

  return (
    <>
      <PageHeader title="Discharge and stock, live" sub="Every figure comes from weighbridge tickets and warehouse transactions." />
      <Loader data={data} error={error}>
        {d => (
          <>
            <div className="grid g4">
              <Kpi value={f0(d.dischargedMt)} label={`MT discharged of ${f0(d.manifestMt)} MT manifested`} />
              <Kpi value={f0(d.bulkOnHandMt)} label="MT bulk stock on hand" />
              <Kpi value={f0(d.bagsOnHand)} label={`bags in stock · ${f0(d.baggedOnHandMt)} MT`} />
              <Kpi value={usdShort(d.billingReady)} label="billing ready to raise" hot />
            </div>

            <div className="card mt">
              <h3>Progress by file</h3>
              {d.progress.map(p => {
                const m = p.manifestMt || 1
                return (
                  <div key={p.fileNo} style={{ margin: '14px 0' }}>
                    <div className="row between" style={{ alignItems: 'baseline' }}>
                      <div><b>{p.fileNo}</b> · {p.vessel} · {p.client} · {p.product}</div>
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
        )}
      </Loader>
    </>
  )
}
