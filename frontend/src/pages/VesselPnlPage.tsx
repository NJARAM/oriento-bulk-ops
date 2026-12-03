import { useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { PnlLine } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Bar, Kpi, Loader, PageHeader } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2, usd, usdShort } from '../lib/format'

export default function VesselPnlPage() {
  const { data, error } = useApi(api.pnl.overview)
  const lookups = useApi(api.lookups)
  const [vesselId, setVesselId] = useState(0)
  const { run, busy } = useAction()
  const [cv, setCv] = useState(0)
  const [cat, setCat] = useState(0)
  const [desc, setDesc] = useState('Supplier invoice')
  const [amount, setAmount] = useState('500')
  const { can } = useAuth()
  const mc = can('ManageCosts')
  const categories = lookups.data?.costCategories ?? []

  return (
    <>
      <PageHeader title="Gross profit per vessel" sub="Revenue and direct costs tracked against each vessel. Labour costs are calculated from operations; other costs are posted against the vessel by category." />
      <Loader data={data} error={error}>
        {d => {
          const P = d.vessels.find(v => v.vesselId === vesselId) ?? d.vessels[0]
          if (!P) return <p className="calc">No vessels yet.</p>
          const max = Math.max(P.totalRevenue, P.totalCost, 1)
          const costVessel = cv || P.vesselId
          const costCat = cat || categories[0]?.id || 0
          const lines = (arr: PnlLine[], color: string) => arr.length === 0 ? <p className="calc">None yet.</p> : arr.map(x => (
            <div key={x.label} style={{ margin: '10px 0' }}>
              <div className="row between" style={{ gap: 8 }}>
                <div><b>{x.label}</b><br /><span className="calc">{x.basis}</span></div>
                <div className="mono none">{usd(x.amount)}</div>
              </div>
              <div style={{ marginTop: 4 }}><Bar parts={[{ pct: x.amount / max * 100, color }]} /></div>
            </div>
          ))
          return (
            <>
              <div className="grid g4">
                <Kpi value={usdShort(d.totalRevenue)} label="Revenue, all vessels" />
                <Kpi value={usdShort(d.totalCost)} label="Direct costs" />
                <Kpi value={usdShort(d.grossProfit)} label="Gross profit" hot />
                <Kpi value={`${f2(d.marginPct)}%`} label="Gross margin" />
              </div>
              <div className="card scroll mt">
                <h3>By vessel</h3>
                <table className="stack">
                  <thead><tr><th>Vessel</th><th>Client</th><th className="n">Received MT</th><th className="n">Revenue</th><th className="n">Cost</th><th className="n">Gross profit</th><th className="n">Margin</th><th className="n">GP per MT</th><th /></tr></thead>
                  <tbody>
                    {d.vessels.map(v => (
                      <tr key={v.vesselId}>
                        <td><b>{v.vessel}</b></td><td>{v.clients || '—'}</td><td className="n">{f0(v.receivedMt)}</td>
                        <td className="n">{f2(v.totalRevenue)}</td><td className="n">{f2(v.totalCost)}</td>
                        <td className="n"><b style={{ color: v.grossProfit < 0 ? 'var(--coral)' : undefined }}>{f2(v.grossProfit)}</b></td>
                        <td className="n">{v.totalRevenue ? `${f2(v.marginPct)}%` : '—'}</td>
                        <td className="n">{v.receivedMt ? f2(v.grossProfitPerMt) : '—'}</td>
                        <td><button className={v.vesselId === P.vesselId ? '' : 'gh'} onClick={() => { setVesselId(v.vesselId); setCv(0) }}>{v.vesselId === P.vesselId ? 'Viewing' : 'View'}</button></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                <p className="note">Amounts in USD. Revenue includes handling and storage earned but not yet invoiced, at each file's own rates. Reimbursable costs are pass-through and excluded.</p>
              </div>

              <h2 style={{ marginTop: 26 }}>{P.vessel}</h2>
              <p className="sub">{P.clients || 'No files'} · {P.files.map(f => `${f.fileNo} ${f.product}`).join(', ')} · {f0(P.receivedMt)} MT received</p>
              <div className="grid g4" style={{ marginBottom: 16 }}>
                <Kpi value={f2(P.totalRevenue)} label="Revenue (USD)" />
                <Kpi value={f2(P.totalCost)} label="Direct costs (USD)" />
                <Kpi value={f2(P.grossProfit)} label="Gross profit (USD)" hot />
                <Kpi value={`${P.totalRevenue ? f2(P.marginPct) : '0.00'}%`} label={`Margin${P.receivedMt ? ` · USD ${f2(P.grossProfitPerMt)} per MT` : ''}`} />
              </div>
              <div className="grid g2">
                <div className="card"><h3>Revenue</h3>{lines(P.revenue, 'var(--teal)')}</div>
                <div className="card"><h3>Direct costs</h3>{lines(P.costs, 'var(--coral)')}
                  {P.reimbursablesPaid > 0 && <p className="note">Pass-through, not in P&amp;L: {usd(P.reimbursablesPaid)} paid for the client, {usd(P.reimbursablesRecharged)} recharged.</p>}
                </div>
              </div>
              <div className="grid g2 mt">
                {mc && <div className="card">
                  <h3>Post a cost to this vessel</h3>
                  <div className="row">
                    <div><label htmlFor="cv">Vessel</label><select id="cv" value={costVessel} onChange={e => setCv(Number(e.target.value))}>{d.vessels.map(v => <option key={v.vesselId} value={v.vesselId}>{v.vessel}</option>)}</select></div>
                    <div><label htmlFor="cc">Category</label><select id="cc" value={costCat} onChange={e => setCat(Number(e.target.value))}>{categories.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></div>
                  </div>
                  <div className="row" style={{ marginTop: 10 }}>
                    <div style={{ flex: '2 1 220px' }}><label htmlFor="cd">Description</label><input id="cd" value={desc} onChange={e => setDesc(e.target.value)} /></div>
                    <div><label htmlFor="ca">Amount (USD)</label><input id="ca" type="number" min="0" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} /></div>
                  </div>
                  <div className="row" style={{ marginTop: 12 }}>
                    <button disabled={busy || !costCat || !(Number(amount) > 0)}
                      onClick={async () => { if (await run(() => api.pnl.addCost(costVessel, costCat, desc, Number(amount)), `${usd(Number(amount))} posted`)) setVesselId(costVessel) }}>
                      Post cost
                    </button>
                  </div>
                  <p className="note">Categories are maintained in <Link to="/master-data">Master data</Link>. In production costs come from supplier invoices tagged with the vessel as a cost centre.</p>
                </div>}
                <div className="card">
                  <h3>Cost entries · {P.vessel}</h3>
                  <div className="scroll">
                    <table className="stack">
                      <thead><tr><th>Date</th><th>Category</th><th>Description</th><th className="n">USD</th><th /></tr></thead>
                      <tbody>
                        {P.costEntries.map(c => (
                          <tr key={c.id}>
                            <td className="nw">{day(c.postedOn)}</td><td>{c.category}</td><td>{c.description}</td><td className="n">{f2(c.amount)}</td>
                            <td>{mc && <button className="gh" disabled={busy} aria-label="Remove cost"
                              onClick={() => window.confirm(`Remove ${c.description} (${usd(c.amount)})?`) && run(() => api.pnl.deleteCost(c.id), 'Cost removed')}>Remove</button>}</td>
                          </tr>
                        ))}
                        {P.costEntries.length === 0 && <tr><td colSpan={5}>No posted costs.</td></tr>}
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
