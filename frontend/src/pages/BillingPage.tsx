import { Link } from 'react-router'
import { api } from '../api/client'
import type { FileBilling, InvoiceRequestKind } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { InvoiceApprovals } from '../components/InvoiceApprovals'
import { InvoiceLinks, Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, f0, f2, kindLabel, usd } from '../lib/format'

export default function BillingPage() {
  const files = useApi(api.billing.files)
  const invoices = useApi(api.billing.invoices)

  return (
    <>
      <PageHeader title="Billing" sub="Handling is billed in two events per file: the advance % on the manifested (or discharged) quantity, then the balance on the actual received quantity once bagging is closed. Every amount uses the rates on that file's tariff. Each invoice is requested by one user and raised when another approves it." />
      <InvoiceApprovals />
      <Loader data={files.data} error={files.error}>
        {list => list.map(f => <FileCard key={f.fileNo} f={f} />)}
      </Loader>

      <div className="card scroll" style={{ marginTop: 16 }}>
        <h3>Invoice register</h3>
        <table className="stack">
          <thead><tr><th>Invoice</th><th>Date</th><th>File no.</th><th>Client</th><th>Type</th><th>Description</th><th className="n">Amount (USD)</th><th /></tr></thead>
          <tbody>
            {(invoices.data ?? []).map(i => (
              <tr key={i.invoiceNo}>
                <td><b><Link to={`/invoices/${encodeURIComponent(i.invoiceNo)}`}>{i.invoiceNo}</Link></b></td><td className="nw">{day(i.issuedOn)}</td><td>{i.fileNo}</td><td>{i.client}</td>
                <td>{kindLabel[i.kind]}</td><td>{i.description}</td><td className="n">{f2(i.signedAmount)}</td><td><InvoiceLinks no={i.invoiceNo} /></td>
              </tr>
            ))}
            {invoices.data?.length === 0 && <tr><td colSpan={8}>No invoices yet.</td></tr>}
          </tbody>
        </table>
      </div>

      <p className="note">Costs paid on clients' behalf are under <Link to="/billing/reimbursements">Billing → Reimbursements</Link>. Account names are placeholders until mapped to Oriento's chart of accounts.</p>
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
  const pendingOf = (k: InvoiceRequestKind) => f.pendingRequests.find(r => r.kind === k)
  const waiting = (k: InvoiceRequestKind) => {
    const r = pendingOf(k)
    return r ? <Pill tone="warn">Awaiting approval · requested by {r.requestedBy}</Pill> : null
  }
  const request = (k: InvoiceRequestKind, call: () => Promise<unknown>) =>
    run(call, `${k === 'Final' && f.finalIsCreditNote ? 'Credit note' : k[0] + k.slice(1).toLowerCase() + ' invoice'} on ${f.fileNo} sent for approval`)

  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <div className="row between" style={{ alignItems: 'baseline' }}>
        <h3 style={{ flex: '1 1 auto' }}>File {f.fileNo} · {f.client} · {f.product} · {f.vessel}{f.destination ? ` → ${f.destination}` : ''}</h3>
        {f.hasTariff
          ? <span className="calc none">Tariff{f.tariffActive ? '' : ' (inactive)'}: {usd(f.handlingRate)}/MT · advance {f.advancePct}% · storage {usd(f.storageRate)}/MT/day after {f.freeDays} days · <Link to={`/tariffs?file=${encodeURIComponent(f.fileNo)}`}>view</Link></span>
          : <span className="none"><Pill tone="warn">No tariff</Pill> <Link to={`/tariffs?new=${encodeURIComponent(f.fileNo)}`}>Create tariff</Link></span>}
      </div>
      <p className="calc" style={{ margin: '-6px 0 12px' }}>BL: {f.billsOfLading.map(b => `${b.blNo} (${f0(b.quantityMt)} MT)`).join(', ')}</p>
      <div className="bill">
        <div className={`ev ${st1}`}>
          <h4>Billing event 1 · Advance {f.advancePct}%</h4>
          <span className="calc">Trigger: manifest loaded / discharge</span>
          <div className="amt">{usd(f.advanceAmount)}</div>
          <div className="calc">{f0(f.advanceBasisMt)} MT × {f.advance ? 'billed' : `${f.advancePct}%`} × {usd(f.handlingRate)}</div>
          <p>{f.advance
            ? <><Pill tone="ok">{f.advance.invoiceNo} · {day(f.advance.issuedOn)}</Pill> <InvoiceLinks no={f.advance.invoiceNo} /></>
            : pendingOf('Advance') ? waiting('Advance')
            : <button className="co" disabled={!mb || !f.canRaiseAdvance || busy} onClick={() => request('Advance', () => api.billing.advance(f.fileNo))}>Request advance invoice</button>}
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
            ? <><Pill tone="ok">{f.final.invoiceNo} · {kindLabel[f.final.kind]} · {day(f.final.issuedOn)}</Pill> <InvoiceLinks no={f.final.invoiceNo} /></>
            : pendingOf('Final') ? waiting('Final')
            : <>
                <button className="co" disabled={!mb || !f.canRaiseFinal || busy} onClick={() => request('Final', () => api.billing.final(f.fileNo))}>
                  {f.finalIsCreditNote ? 'Request credit note' : 'Request final invoice'}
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
          <p>{pendingOf('Storage') ? waiting('Storage')
            : <button className="co" disabled={!mb || !f.canRaiseStorage || busy} onClick={() => request('Storage', () => api.billing.storage(f.fileNo))}>Request storage invoice</button>}</p>
        </div>
      </div>
    </div>
  )
}
