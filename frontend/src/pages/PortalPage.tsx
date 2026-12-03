import { useState } from 'react'
import { api } from '../api/client'
import { useAuth } from '../components/AuthContext'
import { Kpi, Loader, PageHeader } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { f0, kindLabel, usd } from '../lib/format'

export default function PortalPage() {
  const clients = useApi(api.portal.clients)
  const { me, can } = useAuth()
  const staff = can('Staff')
  const [client, setClient] = useState(0)
  const current = client || clients.data?.[0]?.id || 0
  const portal = useApi(() => current ? api.portal.get(current) : Promise.resolve(undefined), [current])

  return (
    <>
      <PageHeader title={staff ? 'Client portal' : `${portal.data?.client ?? me?.clientName ?? ''} · cargo`} sub={staff ? 'What a client sees after signing in: only their own cargo, stock, invoices and documents.' : 'Your cargo, stock, invoices and documents at Oriento.'} />
      {staff && <div className="row" style={{ maxWidth: 420, marginBottom: 16 }}>
        <div>
          <label htmlFor="pc">Viewing as</label>
          <select id="pc" value={current} onChange={e => setClient(Number(e.target.value))}>
            {(clients.data ?? []).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        </div>
      </div>}
      <Loader data={portal.data} error={portal.error}>
        {p => p.files.map(f => (
          <div key={f.fileNo} className="card" style={{ marginBottom: 16 }}>
            <h3>File {f.fileNo} · {f.product} · {f.vessel}</h3>
            <p className="calc" style={{ margin: '-6px 0 0' }}>BL: {f.blNos.join(', ')}</p>
            <div className="ms">{f.milestones.map(m => <div key={m.label} className={m.state}>{m.label}</div>)}</div>
            <div className="grid g4" style={{ marginTop: 14 }}>
              <Kpi card={false} value={f0(f.receivedMt)} label={`MT received of ${f0(f.manifestMt)}`} />
              <Kpi card={false} value={f0(f.bagsOnHand)} label="bags in stock" />
              <Kpi card={false} value={f0(f.bulkOnHandMt)} label="MT bulk in stock" />
              <Kpi card={false} value={f0(f.dispatchedMt)} label="MT dispatched" />
            </div>
            <div className="grid g2" style={{ marginTop: 14 }}>
              <div>
                <h3>Invoices</h3>
                {f.invoices.length ? (
                  <table className="stack">
                    <thead><tr><th>No.</th><th>Type</th><th className="n">Amount</th></tr></thead>
                    <tbody>{f.invoices.map(i => <tr key={i.invoiceNo}><td>{i.invoiceNo}</td><td>{kindLabel[i.kind]}</td><td className="n">{usd(i.signedAmount)}</td></tr>)}</tbody>
                  </table>
                ) : <p className="calc">No invoices yet.</p>}
                <p className="calc">Storage accrued to date: {usd(f.storageAccrued)}</p>
              </div>
              <div>
                <h3>Documents</h3>
                {f.documents.length
                  ? f.documents.map(d => <p key={d.id} style={{ margin: '6px 0' }}>{d.type} · {d.hasContent ? <a href={api.documents.downloadUrl(d.id)}>{d.fileName}</a> : <span className="calc">{d.fileName}</span>}</p>)
                  : <p className="calc">No documents yet.</p>}
              </div>
            </div>
          </div>
        ))}
      </Loader>
    </>
  )
}
