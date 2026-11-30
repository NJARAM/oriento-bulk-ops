import { useState } from 'react'
import { api } from '../api/client'
import type { FileBilling, Tariff } from '../api/types'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAuth } from '../components/AuthContext'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2, kindLabel, usd } from '../lib/format'

export default function BillingPage() {
  const files = useApi(api.billing.files)
  const tariff = useApi(api.tariffs.get)
  const reimb = useApi(api.billing.reimbursables)
  const journals = useApi(api.billing.journals)
  const invoices = useApi(api.billing.invoices)
  const t = tariff.data

  return (
    <>
      <PageHeader title="Billing & journals" sub={t && <>Handling is billed in two events: <b>{t.advancePct}%</b> on the {t.advanceBasis === 'Manifest' ? 'manifested' : 'discharged'} quantity, then <b>{100 - t.advancePct}%</b> on the actual received quantity once bagging is closed. Rate {usd(t.handlingRate)} per MT. Storage is billed from the daily accrual.</>} />
      <Loader data={files.data && t ? { files: files.data, t } : undefined} error={files.error ?? tariff.error}>
        {({ files, t }) => files.map(f => <FileCard key={f.fileNo} f={f} t={t} />)}
      </Loader>

      <div className="grid g2">
        <Reimbursables list={reimb.data ?? []} files={(files.data ?? []).map(f => f.fileNo)} />
        <div className="card">
          <h3>Journals posted to finance</h3>
          <div style={{ maxHeight: 520, overflowY: 'auto' }}>
            {(journals.data ?? []).map(j => (
              <div key={j.id} style={{ marginBottom: 12 }}>
                <b>{j.reference}</b> <span className="calc">{day(j.postedOn)} · {j.narration}</span>
                <table><tbody>
                  {j.lines.map((l, i) => <tr key={i}><td style={{ width: 40 }}>{l.side}</td><td>{l.account}</td><td className="n">{f2(l.amount)}</td></tr>)}
                </tbody></table>
              </div>
            ))}
          </div>
        </div>
      </div>

      <div className="card mt scroll">
        <h3>Invoice register</h3>
        <table className="stack">
          <thead><tr><th>Invoice</th><th>Date</th><th>File no.</th><th>Client</th><th>Type</th><th>Description</th><th className="n">Amount (USD)</th></tr></thead>
          <tbody>
            {(invoices.data ?? []).map(i => (
              <tr key={i.invoiceNo}>
                <td><b>{i.invoiceNo}</b></td><td>{day(i.issuedOn)}</td><td>{i.fileNo}</td><td>{i.client}</td>
                <td>{kindLabel[i.kind]}</td><td>{i.description}</td><td className="n">{f2(i.signedAmount)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="note">Sample tariff and amounts. Account names are placeholders until mapped to Oriento's chart of accounts.</p>
    </>
  )
}

function FileCard({ f, t }: { f: FileBilling; t: Tariff }) {
  const { run, busy } = useAction()
  const mb = useAuth().can('ManageBilling')
  const st1 = f.advance ? 'done' : f.canRaiseAdvance ? 'ready' : ''
  const st2 = f.final ? 'done' : f.canRaiseFinal ? 'ready' : ''
  const st3 = f.canRaiseStorage ? 'ready' : f.storageInvoiced > 0 ? 'done' : ''
  const finalShown = f.baggingClosed || f.final

  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <h3>File {f.fileNo} · {f.client} · {f.product} · {f.vessel}</h3>
      <p className="calc" style={{ margin: '-6px 0 12px' }}>BL: {f.billsOfLading.map(b => `${b.blNo} (${f0(b.quantityMt)} MT)`).join(', ')}</p>
      <div className="bill">
        <div className={`ev ${st1}`}>
          <h4>Billing event 1 · Advance {t.advancePct}%</h4>
          <span className="calc">Trigger: manifest loaded / discharge</span>
          <div className="amt">{usd(f.advanceAmount)}</div>
          <div className="calc">{f0(f.advanceBasisMt)} MT × {f.advance ? 'billed' : `${t.advancePct}%`} × {usd(t.handlingRate)}</div>
          <p>{f.advance
            ? <Pill tone="ok">{f.advance.invoiceNo} · {day(f.advance.issuedOn)}</Pill>
            : <button className="co" disabled={!mb || !f.canRaiseAdvance || busy} onClick={() => run(() => api.billing.advance(f.fileNo), i => `${i.invoiceNo} raised: ${usd(i.amount)}`)}>Raise advance invoice</button>}
          </p>
        </div>

        <div className={`ev ${st2}`}>
          <h4>Billing event 2 · Final {100 - t.advancePct}%</h4>
          <span className="calc">Trigger: bagging closed, actual received confirmed</span>
          {finalShown ? (
            <>
              <div className="amt">{usd(f.finalAmount)}</div>
              <div className="calc">
                {f2(f.final?.basisMt ?? f.receivedMt)} MT × {100 - t.advancePct}% × {usd(t.handlingRate)} = {usd(f.balancePart)}
                {t.trueUp && f.advance && <><br />True-up of advance to actual: {f.trueUp >= 0 ? '+' : ''}{usd(f.trueUp)}</>}
                {f.finalIsCreditNote && <><br /><b>Advance exceeded actual handling: raised as a credit note.</b></>}
              </div>
            </>
          ) : (
            <>
              <div className="amt muted">Pending</div>
              <div className="calc">Calculated on the actual received quantity when bagging closes. Received so far: {f2(f.receivedMt)} MT.</div>
            </>
          )}
          <p>{f.final
            ? <Pill tone="ok">{f.final.invoiceNo} · {kindLabel[f.final.kind]} · {day(f.final.issuedOn)}</Pill>
            : <>
                <button className="co" disabled={!mb || !f.canRaiseFinal || busy} onClick={() => run(() => api.billing.final(f.fileNo), i => `${i.invoiceNo} raised: ${usd(i.amount)}`)}>
                  {f.finalIsCreditNote ? 'Raise credit note' : 'Raise final invoice'}
                </button>{' '}
                {f.finalBlockedReason && <Pill>{f.finalBlockedReason}</Pill>}
              </>}
          </p>
        </div>

        <div className={`ev ${st3}`}>
          <h4>Storage</h4>
          <span className="calc">Daily on closing stock after {t.freeDays} free days</span>
          <div className="amt">{usd(f.storageOutstanding)}</div>
          <div className="calc">
            Accrued {usd(f.storageAccrued)} over {f.chargeableDays} chargeable days · invoiced {usd(f.storageInvoiced)}
            <br />Total handling at actual: {f.receivedMt ? usd(f.actualValue) : '—'}
          </div>
          <p><button className="co" disabled={!mb || !f.canRaiseStorage || busy} onClick={() => run(() => api.billing.storage(f.fileNo), i => `${i.invoiceNo} raised: ${usd(i.amount)}`)}>Raise storage invoice</button></p>
        </div>
      </div>
    </div>
  )
}

function Reimbursables({ list, files }: { list: { id: number; fileNo: string; description: string; amount: number; invoiceNo: string | null }[]; files: string[] }) {
  const { run, busy } = useAction()
  const mb = useAuth().can('ManageBilling')
  const [fileNo, setFileNo] = useState('')
  const [desc, setDesc] = useState('')
  const [amount, setAmount] = useState('')
  const file = fileNo || files[0] || ''

  const add = async () => {
    if (await run(() => api.billing.addReimbursable(file, desc, Number(amount)), 'Reimbursable cost recorded')) { setDesc(''); setAmount('') }
  }

  return (
    <div className="card">
      <h3>Reimbursable costs</h3>
      <div className="scroll">
        <table className="stack">
          <thead><tr><th>File no.</th><th>Cost paid on client's behalf</th><th className="n">Amount</th><th /></tr></thead>
          <tbody>
            {list.map(r => (
              <tr key={r.id}>
                <td>{r.fileNo}</td><td>{r.description}</td><td className="n">{usd(r.amount)}</td>
                <td>{r.invoiceNo
                  ? <Pill tone="ok">Recovered · {r.invoiceNo}</Pill>
                  : <button className="gh" disabled={!mb || busy} onClick={() => run(() => api.billing.recharge(r.id), i => `${i.invoiceNo}: ${usd(i.amount)} recharged`)}>Recharge</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {mb && <>
      <h3 style={{ marginTop: 16 }}>Record a cost paid for a client</h3>
      <div className="row">
        <div><label htmlFor="rf">File no.</label><select id="rf" value={file} onChange={e => setFileNo(e.target.value)}>{files.map(n => <option key={n}>{n}</option>)}</select></div>
        <div style={{ flex: '2 1 220px' }}><label htmlFor="rd">Description</label><input id="rd" value={desc} onChange={e => setDesc(e.target.value)} placeholder="e.g. Port charges" /></div>
        <div><label htmlFor="ra">Amount (USD)</label><input id="ra" type="number" min="0" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} /></div>
      </div>
      <div className="row" style={{ marginTop: 12 }}><button disabled={busy || !file || !desc.trim() || !(Number(amount) > 0)} onClick={add}>Add cost</button></div>
      </>}
    </div>
  )
}
