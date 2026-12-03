import { useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { FileBilling, Reimbursable } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2, kindLabel, usd } from '../lib/format'

export default function BillingPage() {
  const files = useApi(api.billing.files)
  const reimb = useApi(api.billing.reimbursables)
  const invoices = useApi(api.billing.invoices)

  return (
    <>
      <PageHeader title="Billing" sub="Handling is billed in two events per file: the advance % on the manifested (or discharged) quantity, then the balance on the actual received quantity once bagging is closed. Every amount uses the rates on that file's tariff." />
      <Loader data={files.data} error={files.error}>
        {list => list.map(f => <FileCard key={f.fileNo} f={f} />)}
      </Loader>

      <div className="card scroll" style={{ marginTop: 16 }}>
        <h3>Invoice register</h3>
        <table className="stack">
          <thead><tr><th>Invoice</th><th>Date</th><th>File no.</th><th>Client</th><th>Type</th><th>Description</th><th className="n">Amount (USD)</th></tr></thead>
          <tbody>
            {(invoices.data ?? []).map(i => (
              <tr key={i.invoiceNo}>
                <td><b>{i.invoiceNo}</b></td><td className="nw">{day(i.issuedOn)}</td><td>{i.fileNo}</td><td>{i.client}</td>
                <td>{kindLabel[i.kind]}</td><td>{i.description}</td><td className="n">{f2(i.signedAmount)}</td>
              </tr>
            ))}
            {invoices.data?.length === 0 && <tr><td colSpan={7}>No invoices yet.</td></tr>}
          </tbody>
        </table>
      </div>

      <ReimbursementRegister list={reimb.data ?? []} files={files.data ?? []} />
      <p className="note">Account names are placeholders until mapped to Oriento's chart of accounts. Journals are still recorded for each invoice for the finance interface.</p>
    </>
  )
}

function FileCard({ f }: { f: FileBilling }) {
  const { run, busy } = useAction()
  const mb = useAuth().can('ManageBilling')
  const st1 = f.advance ? 'done' : f.canRaiseAdvance ? 'ready' : ''
  const st2 = f.final ? 'done' : f.canRaiseFinal ? 'ready' : ''
  const st3 = f.canRaiseStorage ? 'ready' : f.storageInvoiced > 0 ? 'done' : ''
  const finalShown = f.baggingClosed || f.final

  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <div className="row between" style={{ alignItems: 'baseline' }}>
        <h3 style={{ flex: '1 1 auto' }}>File {f.fileNo} · {f.client} · {f.product} · {f.vessel}</h3>
        <span className="calc none">Tariff: {usd(f.handlingRate)}/MT · advance {f.advancePct}% · storage {usd(f.storageRate)}/MT/day after {f.freeDays} days · <Link to={`/tariffs?file=${encodeURIComponent(f.fileNo)}`}>change</Link></span>
      </div>
      <p className="calc" style={{ margin: '-6px 0 12px' }}>BL: {f.billsOfLading.map(b => `${b.blNo} (${f0(b.quantityMt)} MT)`).join(', ')}</p>
      <div className="bill">
        <div className={`ev ${st1}`}>
          <h4>Billing event 1 · Advance {f.advancePct}%</h4>
          <span className="calc">Trigger: manifest loaded / discharge</span>
          <div className="amt">{usd(f.advanceAmount)}</div>
          <div className="calc">{f0(f.advanceBasisMt)} MT × {f.advance ? 'billed' : `${f.advancePct}%`} × {usd(f.handlingRate)}</div>
          <p>{f.advance
            ? <Pill tone="ok">{f.advance.invoiceNo} · {day(f.advance.issuedOn)}</Pill>
            : <button className="co" disabled={!mb || !f.canRaiseAdvance || busy} onClick={() => run(() => api.billing.advance(f.fileNo), i => `${i.invoiceNo} raised: ${usd(i.amount)}`)}>Raise advance invoice</button>}
          </p>
        </div>

        <div className={`ev ${st2}`}>
          <h4>Billing event 2 · Final {100 - f.advancePct}%</h4>
          <span className="calc">Trigger: bagging closed, actual received confirmed</span>
          {finalShown ? (
            <>
              <div className="amt">{usd(f.finalAmount)}</div>
              <div className="calc">
                {f2(f.final?.basisMt ?? f.receivedMt)} MT × {100 - f.advancePct}% × {usd(f.handlingRate)} = {usd(f.balancePart)}
                {f.trueUp && f.advance && <><br />True-up of advance to actual: {f.trueUpAmount >= 0 ? '+' : ''}{usd(f.trueUpAmount)}</>}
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
          <span className="calc">Daily on closing stock after {f.freeDays} free days at {usd(f.storageRate)}/MT</span>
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

function ReimbursementRegister({ list, files }: { list: Reimbursable[]; files: FileBilling[] }) {
  const { run, busy } = useAction()
  const mb = useAuth().can('ManageBilling')
  const [fileNo, setFileNo] = useState('')
  const [desc, setDesc] = useState('')
  const [amount, setAmount] = useState('')
  const file = files.find(f => f.fileNo === fileNo)
  const outstanding = list.filter(r => !r.invoiceNo).reduce((a, r) => a + r.amount, 0)

  const add = async () => {
    if (await run(() => api.billing.addReimbursable(fileNo, desc, Number(amount)), 'Reimbursable cost recorded')) { setDesc(''); setAmount('') }
  }

  return (
    <div className="card mt">
      <div className="row between" style={{ alignItems: 'baseline' }}>
        <h3 style={{ flex: '1 1 auto' }}>Reimbursement register</h3>
        <span className="calc none">Not yet recharged: <b className="mono">{usd(outstanding)}</b></span>
      </div>
      <div className="scroll">
        <table className="stack">
          <thead><tr><th>Paid</th><th>File no.</th><th>Client</th><th>Vessel</th><th>Cost paid on client's behalf</th><th className="n">Amount (USD)</th><th>Status</th></tr></thead>
          <tbody>
            {list.map(r => (
              <tr key={r.id}>
                <td className="nw">{day(r.paidOn)}</td><td>{r.fileNo}</td><td>{r.client}</td><td>{r.vessel}</td><td>{r.description}</td><td className="n">{f2(r.amount)}</td>
                <td>{r.invoiceNo
                  ? <Pill tone="ok">Recharged · {r.invoiceNo}</Pill>
                  : <button className="gh" disabled={!mb || busy} onClick={() => run(() => api.billing.recharge(r.id), i => `${i.invoiceNo}: ${usd(i.amount)} recharged`)}>Recharge</button>}
                </td>
              </tr>
            ))}
            {list.length === 0 && <tr><td colSpan={7}>No reimbursable costs recorded.</td></tr>}
          </tbody>
        </table>
      </div>

      {mb && <>
        <h3 style={{ marginTop: 18 }}>Record a cost paid for a client</h3>
        <div className="row">
          <div>
            <label htmlFor="rf">File no.</label>
            <select id="rf" value={fileNo} onChange={e => setFileNo(e.target.value)}>
              <option value="">Choose a file…</option>
              {files.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo}</option>)}
            </select>
          </div>
          <div><label htmlFor="rc">Customer</label><input id="rc" value={file?.client ?? ''} readOnly placeholder="Filled from the file" tabIndex={-1} /></div>
          <div><label htmlFor="rv">Vessel</label><input id="rv" value={file?.vessel ?? ''} readOnly placeholder="Filled from the file" tabIndex={-1} /></div>
        </div>
        <div className="row" style={{ marginTop: 10 }}>
          <div style={{ flex: '2 1 260px' }}><label htmlFor="rd">Description</label><input id="rd" value={desc} onChange={e => setDesc(e.target.value)} placeholder="e.g. Port charges" /></div>
          <div><label htmlFor="ra">Amount (USD)</label><input id="ra" type="number" min="0" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} /></div>
          <button className="none" disabled={busy || !fileNo || !desc.trim() || !(Number(amount) > 0)} onClick={add}>Add cost</button>
        </div>
      </>}
    </div>
  )
}
