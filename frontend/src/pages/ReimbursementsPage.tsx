import { useState } from 'react'
import { api } from '../api/client'
import type { CargoFile, Option } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { useApp } from '../components/AppContext'
import { InvoiceLinks, Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f2, usd } from '../lib/format'

interface Line { key: number; fileNo: string; portChargeId: number; description: string; amount: string; paidOn: string }
const today = () => new Date().toISOString().slice(0, 10)
let nextKey = 1
const blankLine = (fileNo = ''): Line => ({ key: nextKey++, fileNo, portChargeId: 0, description: '', amount: '', paidOn: today() })

/** Reimbursement register: costs paid on clients' behalf, recharged to them on a reimbursement invoice. */
export default function ReimbursementsPage() {
  const list = useApi(api.billing.reimbursables)
  const files = useApi(api.files.list)
  const lookups = useApi(api.lookups)
  const { run, busy } = useAction()
  const mb = useAuth().can('ManageBilling')
  const [filter, setFilter] = useState<'all' | 'open' | 'recharged'>('all')

  const rows = (list.data ?? []).filter(r => filter === 'all' || (filter === 'open' ? !r.invoiceNo : !!r.invoiceNo))
  const outstanding = (list.data ?? []).filter(r => !r.invoiceNo).reduce((a, r) => a + r.amount, 0)

  return (
    <>
      <PageHeader title="Reimbursements" sub="Port charges and other costs Oriento pays on a client's behalf. Request a recharge on each one; the reimbursement invoice is raised when another user approves it (Billing → Invoices awaiting approval)." />

      {mb && <MultiLineForm files={files.data ?? []} charges={lookups.data?.portCharges ?? []} />}

      <div className="card mt">
        <div className="row between" style={{ alignItems: 'end' }}>
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Reimbursement register</h3>
          <span className="calc none">Not yet recharged: <b className="mono">{usd(outstanding)}</b></span>
          <div style={{ flex: '0 1 200px' }}>
            <label htmlFor="rfl" className="sr">Show</label>
            <select id="rfl" value={filter} onChange={e => setFilter(e.target.value as typeof filter)}>
              <option value="all">All costs</option>
              <option value="open">Not yet recharged</option>
              <option value="recharged">Recharged</option>
            </select>
          </div>
        </div>
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={list.data} error={list.error}>
            {() => (
              <table className="stack">
                <thead><tr><th>Paid</th><th>File no.</th><th>Customer</th><th>Vessel</th><th>Port charge</th><th>Cost paid on client's behalf</th><th className="n">Amount (USD)</th><th>Status</th></tr></thead>
                <tbody>
                  {rows.map(r => (
                    <tr key={r.id}>
                      <td className="nw">{day(r.paidOn)}</td><td className="nw">{r.fileNo}</td><td>{r.client}</td><td>{r.vessel}</td><td>{r.portCharge ?? <span className="calc">—</span>}</td><td>{r.description}</td><td className="n">{f2(r.amount)}</td>
                      <td>{r.invoiceNo
                        ? <><Pill tone="ok">Recharged · {r.invoiceNo}</Pill> <InvoiceLinks no={r.invoiceNo} /></>
                        : r.pendingRequestId
                          ? <Pill tone="warn">Recharge awaiting approval</Pill>
                          : <button className="gh" disabled={!mb || busy} onClick={() => run(() => api.billing.recharge(r.id), `Recharge of ${usd(r.amount)} to ${r.client} sent for approval`)}>Request recharge</button>}
                      </td>
                    </tr>
                  ))}
                  {rows.length === 0 && <tr><td colSpan={8}>Nothing to show.</td></tr>}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
      </div>
    </>
  )
}

function MultiLineForm({ files, charges }: { files: CargoFile[]; charges: Option[] }) {
  const { toast, changed } = useApp()
  const [lines, setLines] = useState<Line[]>(() => [blankLine()])
  const [errors, setErrors] = useState('')
  const [busy, setBusy] = useState(false)
  const byNo = new Map(files.map(f => [f.fileNo, f]))
  const set = (key: number, patch: Partial<Line>) => setLines(ls => ls.map(l => l.key === key ? { ...l, ...patch } : l))
  const filled = lines.filter(l => l.fileNo || l.portChargeId || l.description.trim() || l.amount)
  const total = filled.reduce((a, l) => a + (Number(l.amount) || 0), 0)

  const submit = async () => {
    const bad = filled.map((l, i) => (!l.fileNo || !l.portChargeId || !(Number(l.amount) > 0)) ? `Line ${i + 1}: choose a file and a port charge, and enter an amount` : '').filter(Boolean)
    if (filled.length === 0) return setErrors('Enter at least one line.')
    if (bad.length) return setErrors(bad.join('\n'))
    setBusy(true)
    setErrors('')
    try {
      const saved = await api.billing.addReimbursables(filled.map(l => ({ fileNo: l.fileNo, portChargeId: l.portChargeId || null, description: l.description.trim(), amount: Number(l.amount), paidOn: l.paidOn || null })))
      toast(`${saved.length} cost${saved.length > 1 ? 's' : ''} recorded · ${usd(saved.reduce((a, r) => a + r.amount, 0))}`)
      setLines([blankLine()])
      changed()
    } catch (e) {
      setErrors(e instanceof Error ? e.message : String(e))
    } finally { setBusy(false) }
  }

  return (
    <div className="card">
      <h3>Record costs paid for clients</h3>
      <p className="calc" style={{ marginTop: -6 }}>Add as many lines as you need, then submit them together. Customer and vessel fill in from the file.</p>
      <div className="scroll">
        <table className="stack">
          <thead><tr><th>File no.</th><th>Customer</th><th>Vessel</th><th>Port charge</th><th>Note (optional)</th><th>Date paid</th><th className="n">Amount (USD)</th><th /></tr></thead>
          <tbody>
            {lines.map((l, i) => {
              const f = byNo.get(l.fileNo)
              return (
                <tr key={l.key}>
                  <td style={{ minWidth: 150 }}>
                    <select aria-label={`File, line ${i + 1}`} value={l.fileNo} onChange={e => set(l.key, { fileNo: e.target.value })}>
                      <option value="">Choose…</option>
                      {files.map(x => <option key={x.fileNo} value={x.fileNo}>{x.fileNo}</option>)}
                    </select>
                  </td>
                  <td>{f?.client ?? <span className="calc">—</span>}</td>
                  <td>{f?.vessel ?? <span className="calc">—</span>}</td>
                  <td style={{ minWidth: 200 }}>
                    <select aria-label={`Port charge, line ${i + 1}`} value={l.portChargeId || ''} onChange={e => set(l.key, { portChargeId: Number(e.target.value) })}>
                      <option value="">Choose…</option>
                      {charges.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                    </select>
                  </td>
                  <td style={{ minWidth: 180 }}><input aria-label={`Note, line ${i + 1}`} maxLength={150} value={l.description} placeholder="e.g. receipt no." onChange={e => set(l.key, { description: e.target.value })} /></td>
                  <td style={{ minWidth: 150 }}><input aria-label={`Date paid, line ${i + 1}`} type="date" value={l.paidOn} onChange={e => set(l.key, { paidOn: e.target.value })} /></td>
                  <td className="n" style={{ minWidth: 130 }}><input aria-label={`Amount, line ${i + 1}`} type="number" min="0" step="0.01" style={{ textAlign: 'right' }} value={l.amount} onChange={e => set(l.key, { amount: e.target.value })} /></td>
                  <td><button className="gh" disabled={lines.length < 2} onClick={() => setLines(ls => ls.filter(x => x.key !== l.key))} aria-label={`Remove line ${i + 1}`}>Remove</button></td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <div className="row between" style={{ marginTop: 10 }}>
        <div className="row none" style={{ gap: 6 }}>
          <button className="gh" onClick={() => setLines(ls => [...ls, blankLine(ls[ls.length - 1]?.fileNo ?? '')])}>Add line</button>
          <button className="gh" onClick={() => setLines(ls => [...ls, ...Array.from({ length: 4 }, () => blankLine(ls[ls.length - 1]?.fileNo ?? ''))])}>Add 4 lines</button>
        </div>
        <div className="none">{filled.length} line{filled.length === 1 ? '' : 's'} · total <b className="mono">{usd(total)}</b></div>
      </div>
      <p className="err" role="alert">{errors}</p>
      <div className="row">
        <button className="co" disabled={busy} onClick={() => void submit()}>Submit {filled.length > 1 ? `${filled.length} lines` : 'line'}</button>
        <button className="gh" disabled={busy} onClick={() => { setLines([blankLine()]); setErrors('') }}>Clear</button>
      </div>
    </div>
  )
}
