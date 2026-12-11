import { useState } from 'react'
import { api } from '../api/client'
import type { PortalFile } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { InvoiceLinks, Loader } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { day, f0, f2, kindLabel } from '../lib/format'

export default function PortalPage() {
  const clients = useApi(api.portal.clients)
  const { me, can } = useAuth()
  const staff = can('Staff')
  const [client, setClient] = useState(0)
  const current = client || clients.data?.[0]?.id || 0
  const portal = useApi(() => current ? api.portal.get(current) : Promise.resolve(undefined), [current])
  const clientName = portal.data?.client ?? me?.clientName ?? ''

  return (
    <div className="portal">
      <div className="portal-head">
        <div>
          <h2>{staff ? 'Client portal' : clientName}</h2>
          <p className="sub" style={{ margin: 0 }}>{staff ? 'What each client sees after signing in: only their own cargo, stock, invoices and documents.' : 'Your cargo, stock, invoices and documents at Oriento.'}</p>
        </div>
        {staff && (
          <div className="portal-viewas">
            <label htmlFor="pc">Viewing as</label>
            <select id="pc" value={current} onChange={e => setClient(Number(e.target.value))}>
              {(clients.data ?? []).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </div>
        )}
      </div>

      <Loader data={portal.data} error={portal.error ?? clients.error}>
        {p => p.files.length === 0
          ? <div className="card calc">{staff ? `${p.client} has no cargo files yet.` : 'You have no cargo files with us yet.'}</div>
          : p.files.map(f => <FileView key={f.fileNo} f={f} />)}
      </Loader>
    </div>
  )
}

const statusTone: Record<string, string> = {
  'Awaiting vessel': 'muted', Discharging: 'info', 'Bagging in progress': 'active', 'Bagging closed': 'info', Dispatching: 'active', Completed: 'ok',
}
const remainingCaption = (f: PortalFile) =>
  f.receivedMt <= 0 ? 'Awaiting first truck' : f.receivedMt >= f.manifestMt ? 'Fully received' : `${f0(f.manifestMt - f.receivedMt)} MT to go`

function FileView({ f }: { f: PortalFile }) {
  const lastDone = f.milestones.reduce((a, m, i) => (m.state !== 'todo' ? i : a), -1)
  const progress = f.milestones.length > 1 ? Math.max(0, lastDone) / (f.milestones.length - 1) : 0
  const pct = f.manifestMt > 0 ? Math.min(100, (f.receivedMt / f.manifestMt) * 100) : 0
  const loss = Math.max(0, f.receivedMt - f.dispatchedMt - f.baggedOnHandMt - f.bulkOnHandMt)

  return (
    <section className="portal-file">
      {/* ---- header + journey ---- */}
      <div className="card portal-hero">
        <div className="portal-hero-top">
          <div>
            <span className="portal-eyebrow">Cargo file</span>
            <h1 className="portal-fileno mono">{f.fileNo}</h1>
            <div className="portal-tags">
              <span className="tag tag-product">{f.product}</span>
              <span className="tag">{f.vessel}{f.voyage ? ` · ${f.voyage}` : ''}</span>
              {f.destination && <span className="tag">To {f.destination}</span>}
              {f.blNos.map(b => <span key={b} className="tag tag-mono">BL {b}</span>)}
            </div>
          </div>
          <span className={`portal-status ${statusTone[f.status] ?? 'info'}`}><i aria-hidden="true" />{f.status}</span>
        </div>

        <ol className="stepper" aria-label="Cargo progress" style={{ ['--steps' as string]: f.milestones.length, ['--progress' as string]: progress }}>
          {f.milestones.map(m => (
            <li key={m.label} className={m.state} aria-current={m.state === 'current' ? 'step' : undefined}>
              <span className="dot" aria-hidden="true">
                {m.state === 'done' && <svg viewBox="0 0 24 24" width="16" height="16"><path d="M5 12l5 5 9-10" /></svg>}
                {m.state === 'current' && <b />}
              </span>
              <span className="label">{m.label}</span>
            </li>
          ))}
        </ol>
      </div>

      {/* ---- key figures ---- */}
      <div className="portal-kpis">
        <div className="card portal-kpi">
          <span className="portal-kpi-label">Received</span>
          <div className="portal-received">
            <Donut pct={pct} label={`${f0(f.receivedMt)} of ${f0(f.manifestMt)} MT received`} />
            <div>
              <div className="portal-big"><b className="mono">{f0(f.receivedMt)}</b><span>MT</span></div>
              <span className="calc">of {f0(f.manifestMt)} MT</span><br />
              <span className="calc">{remainingCaption(f)}</span>
            </div>
          </div>
        </div>
        <div className="card portal-kpi">
          <span className="portal-kpi-label">Bagged in stock</span>
          <div className="portal-big"><b className="mono">{f0(f.bagsOnHand)}</b><span>bags</span></div>
          <span className="calc">{f.bags.length ? f.bags.map(b => `${f0(b.onHand)} × ${b.bagSize}`).join(' · ') : f.status === 'Bagging in progress' ? 'Bagging ongoing' : 'No bags in stock'}</span>
          {f.baggedOnHandMt > 0 && <span className="calc">{f2(f.baggedOnHandMt)} MT</span>}
        </div>
        <div className="card portal-kpi">
          <span className="portal-kpi-label">Bulk in stock</span>
          <div className="portal-big"><b className="mono">{f0(f.bulkOnHandMt)}</b><span>MT</span></div>
          <span className="calc">{f.bulkOnHandMt > 0.5 ? 'Awaiting bagging' : f.receivedMt > 0 ? 'All bulk bagged' : 'Nothing received yet'}</span>
        </div>
        <div className="card portal-kpi">
          <span className="portal-kpi-label">Dispatched</span>
          <div className="portal-big"><b className="mono">{f0(f.dispatchedMt)}</b><span>MT</span></div>
          <span className="calc">{f.dispatchedMt <= 0 ? 'Dispatch not started' : f.status === 'Completed' ? 'Fully dispatched' : 'Dispatch in progress'}</span>
        </div>
      </div>

      {/* ---- breakdown + invoices & documents ---- */}
      <div className="portal-two">
        <div className="card">
          <h3>Where your {f0(f.receivedMt)} MT is now</h3>
          {f.receivedMt <= 0 ? <p className="calc">Nothing has been received yet. This fills in as trucks are weighed in.</p> : (
            <>
              <div className="portal-stack" role="img" aria-label={`Dispatched ${f0(f.dispatchedMt)} MT, bagged ${f0(f.baggedOnHandMt)} MT, bulk ${f0(f.bulkOnHandMt)} MT`}>
                {[['disp', f.dispatchedMt, 'Dispatched'], ['bag', f.baggedOnHandMt, 'Bagged'], ['bulk', f.bulkOnHandMt, 'Bulk']].map(([k, v, l]) => {
                  const w = (Number(v) / f.receivedMt) * 100
                  return w > 0.4 ? <div key={k as string} className={`seg ${k}`} style={{ width: `${w}%` }} title={`${l}: ${f2(Number(v))} MT`}>{w > 40 ? `${l} · ${f0(Number(v))} MT` : w > 16 ? `${f0(Number(v))}` : ''}</div> : null
                })}
              </div>
              <ul className="portal-legend">
                <li><i className="disp" />Dispatched<b className="mono">{f2(f.dispatchedMt)} MT</b></li>
                <li><i className="bag" />Bagged in stock<b className="mono">{f2(f.baggedOnHandMt)} MT</b></li>
                <li><i className="bulk" />Bulk in stock<b className="mono">{f2(f.bulkOnHandMt)} MT</b></li>
                {loss >= 0.01 && <li><i className="loss" />Handling loss<b className="mono">{f2(loss)} MT</b></li>}
              </ul>
            </>
          )}
        </div>

        <div className="card portal-side">
          <div>
            <h3>Invoices</h3>
            {f.invoices.length === 0 ? (
              <div className="portal-empty"><span className="calc">No invoices yet</span><span>Storage accrued <b className="mono">USD {f2(f.storageAccrued)}</b></span></div>
            ) : (
              <>
                <ul className="portal-invoices">
                  {f.invoices.map(i => (
                    <li key={i.invoiceNo}>
                      <div><b>{i.invoiceNo}</b><span className="calc">{kindLabel[i.kind]} · {day(i.issuedOn)}</span><InvoiceLinks no={i.invoiceNo} /></div>
                      <b className={`mono ${i.signedAmount < 0 ? 'neg' : ''}`}>USD {f2(i.signedAmount)}</b>
                    </li>
                  ))}
                </ul>
                <div className="portal-total">
                  <span>Total billed</span><b className="mono">USD {f2(f.invoices.reduce((a, i) => a + i.signedAmount, 0))}</b>
                </div>
                <p className="calc" style={{ margin: '8px 0 0' }}>Storage accrued to date: USD {f2(f.storageAccrued)}</p>
              </>
            )}
          </div>
          <div>
            <h3>Documents</h3>
            {f.documents.length === 0 ? <div className="portal-empty"><span className="calc">No documents yet</span></div> : (
              <div className="portal-docs">
                {f.documents.map(d => {
                  const body = (
                    <>
                      <svg className="doc-icon" viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" /><path d="M14 3v5h5" /></svg>
                      <span className="doc-text"><b>{d.type}</b><span className="calc">{d.fileName}{d.blNo ? ` · ${d.blNo}` : ''}</span></span>
                      {d.hasContent
                        ? <svg className="doc-get" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true"><path d="M12 4v12M6 11l6 6 6-6M5 20h14" /></svg>
                        : <span className="calc">Not online</span>}
                    </>
                  )
                  return d.hasContent
                    ? <a key={d.id} className="portal-doc" href={api.documents.downloadUrl(d.id)} aria-label={`Download ${d.type}, ${d.fileName}`}>{body}</a>
                    : <div key={d.id} className="portal-doc off">{body}</div>
                })}
              </div>
            )}
          </div>
        </div>
      </div>
    </section>
  )
}

function Donut({ pct, label }: { pct: number; label: string }) {
  const r = 38, c = 2 * Math.PI * r
  return (
    <div className="donut">
      <svg viewBox="0 0 96 96" width="96" height="96" role="img" aria-label={`${label}, ${pct.toFixed(1)} percent`}>
        <circle cx="48" cy="48" r={r} className="track" />
        {pct > 0 && <circle cx="48" cy="48" r={r} className="value" strokeDasharray={`${(pct / 100) * c} ${c}`} transform="rotate(-90 48 48)" />}
      </svg>
      <span className="mono">{pct >= 99.95 ? '100' : pct.toFixed(pct < 10 ? 1 : 0)}%</span>
    </div>
  )
}
