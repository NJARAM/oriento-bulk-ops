import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { BillOfLading, CargoFile, Lookups, Option, SaveFileRequest } from '../api/types'
import { useApp } from '../components/AppContext'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2 } from '../lib/format'

interface Draft extends SaveFileRequest { fileNo: string | null; locked: boolean; hasInvoices: boolean; clientName: string; productName: string; hadDestination?: boolean }

const blank = (): Draft => ({ fileNo: null, locked: false, hasInvoices: false, vessel: '', voyage: '', eta: new Date().toISOString().slice(0, 10), clientId: 0, productId: 0, clientName: '', productName: '', destination: '', billsOfLading: [{ blNo: '', quantityMt: 0 }] })
const fromFile = (f: CargoFile): Draft => ({ fileNo: f.fileNo, locked: f.manifestLocked, hasInvoices: f.hasInvoices, vessel: f.vessel, voyage: f.voyage, eta: f.eta, clientId: f.clientId, productId: f.productId, clientName: f.client, productName: f.product, destination: f.destination ?? '', hadDestination: !!f.destination, billsOfLading: f.billsOfLading.map(b => ({ ...b })) })

export default function DocumentationPage() {
  const files = useApi(api.files.list)
  const lookups = useApi(api.lookups)
  const [draft, setDraft] = useState<Draft | null>(null)
  const formRef = useRef<HTMLDivElement>(null)
  const mf = useAuth().can('ManageFiles')

  const edit = (d: Draft) => { setDraft(d); requestAnimationFrame(() => formRef.current?.scrollIntoView({ behavior: 'smooth' })) }

  return (
    <>
      <PageHeader title="Documentation" sub="The documentation officer opens a file for each cargo. Its file number is used everywhere else: receiving, bagging, billing and dispatch." />
      <div className="card">
        <div className="row between">
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Files: manifest register</h3>
          {mf && <button className="co none" onClick={() => edit(blank())}>New file</button>}
        </div>
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={files.data} error={files.error}>
            {list => (
              <table className="stack">
                <thead><tr><th>File no.</th><th>Vessel / voyage</th><th>Client</th><th>Product</th><th>Destination</th><th>BL numbers</th><th className="n">Manifest MT</th><th className="n">Received MT</th><th>Status</th><th /></tr></thead>
                <tbody>
                  {list.map(f => (
                    <tr key={f.fileNo}>
                      <td><b>{f.fileNo}</b></td>
                      <td>{f.vessel}<br /><span className="calc">{f.voyage} · ETA {day(f.eta)}</span></td>
                      <td>{f.client}</td><td>{f.product}</td><td>{f.destination ?? <span className="calc">—</span>}</td>
                      <td>{f.billsOfLading.map(b => <div key={b.blNo} className="nw">{b.blNo} <span className="calc">{f0(b.quantityMt)}</span></div>)}</td>
                      <td className="n">{f0(f.manifestMt)}</td><td className="n">{f0(f.receivedMt)}</td>
                      <td><Pill tone={f.baggingClosed ? 'ok' : f.receivedMt > 0 ? 'info' : undefined}>{f.status}</Pill></td>
                      <td>{mf && <button className="gh" onClick={() => edit(fromFile(f))}>Edit</button>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
      </div>

      {draft && lookups.data && <div ref={formRef}><FileForm draft={draft} setDraft={setDraft} lookups={lookups.data} /></div>}

      <div className="grid g21 mt">
        <Documents files={files.data ?? []} types={lookups.data?.documentTypes ?? []} canUpload={mf} />
      </div>
    </>
  )
}

/** Drop-down that also lists the file's current entry if it has since been deactivated. */
function withCurrent(options: Option[], id: number, name: string) {
  return id && !options.some(o => o.id === id) ? [...options, { id, name: `${name} (inactive)` }] : options
}

function FileForm({ draft, setDraft, lookups }: { draft: Draft; setDraft: (d: Draft | null) => void; lookups: Lookups }) {
  const { toast, changed } = useApp()
  const canMaster = useAuth().can('ManageMasterData')
  const [errors, setErrors] = useState('')
  const [busy, setBusy] = useState(false)
  const total = draft.billsOfLading.reduce((a, b) => a + (Number(b.quantityMt) || 0), 0)
  const set = (patch: Partial<Draft>) => setDraft({ ...draft, ...patch })
  const setBl = (i: number, patch: Partial<BillOfLading>) => set({ billsOfLading: draft.billsOfLading.map((b, j) => j === i ? { ...b, ...patch } : b) })
  const clients = withCurrent(lookups.clients, draft.clientId, draft.clientName)
  const products = withCurrent(lookups.products, draft.productId, draft.productName)

  const save = async () => {
    if (!draft.destination.trim() && (!draft.fileNo || draft.hadDestination)) return setErrors('Enter the cargo destination')
    setBusy(true)
    try {
      const body: SaveFileRequest = { vessel: draft.vessel, voyage: draft.voyage, eta: draft.eta, clientId: draft.clientId, productId: draft.productId, destination: draft.destination.trim(), billsOfLading: draft.billsOfLading }
      const r = draft.fileNo ? await api.files.update(draft.fileNo, body) : await api.files.create(body)
      toast(`File ${r.file.fileNo} ${draft.fileNo ? 'updated' : 'created'}: ${f0(r.file.manifestMt)} MT on ${r.file.billsOfLading.length} BL(s).${r.warning ? ' ' + r.warning : ''}`)
      setDraft(null)
      changed()
    } catch (e) {
      setErrors(e instanceof Error ? e.message : String(e))
    } finally { setBusy(false) }
  }

  return (
    <div className="card mt" style={{ borderColor: 'var(--gold)' }}>
      <h3>{draft.fileNo ? <>Update manifest · <span className="mono">{draft.fileNo}</span></> : 'New file'}</h3>
      {draft.locked && <p className="calc"><Pill tone="warn">Locked</Pill> Bagging is closed or final billing is raised, so BL quantities can no longer change.</p>}
      {draft.hasInvoices && !draft.locked && <p className="calc"><Pill tone="warn">Note</Pill> Invoices exist on this file: the client cannot change, and a changed manifest is corrected in the final invoice true-up.</p>}
      <div className="row">
        <div>
          <label htmlFor="fc">Client *</label>
          <select id="fc" value={draft.clientId || ''} disabled={draft.hasInvoices} onChange={e => set({ clientId: Number(e.target.value) })}>
            <option value="">Choose a client…</option>
            {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        </div>
        <div>
          <label htmlFor="fp">Product *</label>
          <select id="fp" value={draft.productId || ''} onChange={e => set({ productId: Number(e.target.value) })}>
            <option value="">Choose a product…</option>
            {products.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
        </div>
      </div>
      {canMaster && clients.length === 0 && <p className="calc">No clients yet. <Link to="/master-data">Add clients in Master data</Link>.</p>}
      <div className="row" style={{ marginTop: 10 }}>
        <div>
          <label htmlFor="fv">Vessel name *</label>
          <input id="fv" list="vesselList" value={draft.vessel} placeholder="Pick or type a new vessel" onChange={e => set({ vessel: e.target.value })} />
          <datalist id="vesselList">{lookups.vessels.map(v => <option key={v.id} value={v.name} />)}</datalist>
        </div>
        <div><label htmlFor="fvo">Voyage *</label><input id="fvo" value={draft.voyage} onChange={e => set({ voyage: e.target.value })} /></div>
        <div><label htmlFor="feta">ETA</label><input id="feta" type="date" value={draft.eta} onChange={e => set({ eta: e.target.value })} /></div>
      </div>
      <div className="row" style={{ marginTop: 10 }}>
        <div style={{ flex: '2 1 320px' }}>
          <label htmlFor="fdest">Cargo destination *</label>
          <input id="fdest" list="destList" maxLength={120} value={draft.destination} placeholder="Where the cargo goes, e.g. Lusaka, Zambia" onChange={e => set({ destination: e.target.value })} />
          <datalist id="destList">{lookups.destinations.map(d => <option key={d} value={d} />)}</datalist>
        </div>
      </div>
      <h3 style={{ marginTop: 16 }}>Bills of lading on this file</h3>
      <div className="scroll">
        <table className="stack">
          <thead><tr><th>BL number</th><th className="n">Quantity MT</th><th /></tr></thead>
          <tbody>
            {draft.billsOfLading.map((b, i) => (
              <tr key={i}>
                <td><input aria-label={`BL number line ${i + 1}`} value={b.blNo} placeholder="BL number" disabled={draft.locked} onChange={e => setBl(i, { blNo: e.target.value })} /></td>
                <td className="n"><input aria-label={`Quantity line ${i + 1}`} type="number" min="0" step="0.001" style={{ textAlign: 'right' }} disabled={draft.locked}
                  value={b.quantityMt || ''} onChange={e => setBl(i, { quantityMt: Number(e.target.value) || 0 })} /></td>
                <td><button className="gh" disabled={draft.billsOfLading.length < 2 || draft.locked} onClick={() => set({ billsOfLading: draft.billsOfLading.filter((_, j) => j !== i) })}>Remove</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="row between" style={{ marginTop: 10 }}>
        <button className="gh none" disabled={draft.locked} onClick={() => set({ billsOfLading: [...draft.billsOfLading, { blNo: '', quantityMt: 0 }] })}>Add BL</button>
        <div className="none">Total manifest: <b className="mono">{f2(total)} MT</b> on {draft.billsOfLading.length} BL(s)</div>
      </div>
      {!draft.fileNo && <p className="note">The new file starts with the default tariff, so billing is active as soon as it is saved. Agreed client rates are changed per file under Tariffs.</p>}
      <p className="calc err">{errors}</p>
      <div className="row">
        <button className="co" disabled={busy} onClick={save}>{draft.fileNo ? 'Save changes' : 'Create file'}</button>
        <button className="gh" onClick={() => setDraft(null)}>Cancel</button>
      </div>
    </div>
  )
}

function Documents({ files, types, canUpload }: { files: CargoFile[]; types: Option[]; canUpload: boolean }) {
  const [filter, setFilter] = useState('')
  const docs = useApi(() => api.documents.list(filter || undefined), [filter])
  const { run, busy } = useAction()
  const [fileNo, setFileNo] = useState('')
  const [bl, setBl] = useState('')
  const [typeId, setTypeId] = useState(0)
  const input = useRef<HTMLInputElement>(null)
  const target = fileNo || files[0]?.fileNo || ''
  const targetFile = files.find(f => f.fileNo === target)
  const type = typeId || types[0]?.id || 0

  const upload = async () => {
    const file = input.current?.files?.[0]
    if (!file) return void run(() => Promise.reject(new Error('Choose a file to upload')))
    const form = new FormData()
    form.append('fileNo', target)
    form.append('documentTypeId', String(type))
    if (bl) form.append('blNo', bl)
    form.append('file', file)
    if (await run(() => api.documents.upload(form), `Document loaded to file ${target}`) && input.current) input.current.value = ''
  }

  return (
    <>
      <div className="card">
        <h3>Documents</h3>
        <div className="row"><div>
          <label htmlFor="df">Show</label>
          <select id="df" value={filter} onChange={e => setFilter(e.target.value)}>
            <option value="">All files</option>
            {files.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
          </select>
        </div></div>
        <div className="scroll" style={{ marginTop: 12 }}>
          <table className="stack">
            <thead><tr><th>File no.</th><th>BL</th><th>Type</th><th>Document</th><th>Loaded</th></tr></thead>
            <tbody>
              {(docs.data ?? []).map(d => (
                <tr key={d.id}>
                  <td>{d.fileNo}</td><td className="nw">{d.blNo ?? 'All BLs'}</td><td>{d.type}</td>
                  <td>{d.hasContent ? <a href={api.documents.downloadUrl(d.id)}>{d.fileName}</a> : d.fileName}</td>
                  <td>{day(d.uploadedAt)}</td>
                </tr>
              ))}
              {docs.data?.length === 0 && <tr><td colSpan={5}>No documents yet.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {canUpload && <div className="card">
        <h3>Load a document</h3>
        <div className="row"><div>
          <label htmlFor="dl">File no.</label>
          <select id="dl" value={target} onChange={e => { setFileNo(e.target.value); setBl('') }}>
            {files.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
          </select>
        </div></div>
        {targetFile && <p className="calc" style={{ margin: '6px 0 0' }}>{targetFile.client} · {targetFile.vessel} · {targetFile.product}</p>}
        <div className="row" style={{ marginTop: 10 }}>
          <div><label htmlFor="dbl">BL</label>
            <select id="dbl" value={bl} onChange={e => setBl(e.target.value)}>
              <option value="">All BLs on file</option>
              {targetFile?.billsOfLading.map(b => <option key={b.blNo}>{b.blNo}</option>)}
            </select>
          </div>
          <div><label htmlFor="dt">Type</label>
            <select id="dt" value={type} onChange={e => setTypeId(Number(e.target.value))}>{types.map(x => <option key={x.id} value={x.id}>{x.name}</option>)}</select>
          </div>
        </div>
        <div style={{ marginTop: 10 }}><label htmlFor="dfile">File</label><input id="dfile" type="file" ref={input} /></div>
        <div className="row" style={{ marginTop: 12 }}><button disabled={busy || !target || !type} onClick={upload}>Upload</button></div>
        <p className="note">PDF or image, up to 25 MB.</p>
      </div>}
    </>
  )
}
