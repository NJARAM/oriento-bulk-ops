import { useState } from 'react'
import { api } from '../api/client'
import type { InvoiceRequest, InvoiceRequestKind } from '../api/types'
import { useAction, useApi } from '../hooks/useApi'
import { f2, stamp, usd } from '../lib/format'
import { useAuth } from './AuthContext'
import { Loader } from './ui'

const requestKindLabel: Record<InvoiceRequestKind, string> = {
  Advance: 'Advance invoice', Final: 'Final invoice', Storage: 'Storage invoice', Recharge: 'Reimbursement recharge',
}

/**
 * Maker-checker queue for invoices: each request is raised (numbered and journalised) only when a user other than
 * the requester approves it. The requester may withdraw their own request.
 */
export function InvoiceApprovals() {
  const list = useApi(() => api.billing.requests('Pending'))
  const { run, busy } = useAction()
  const { me, can } = useAuth()
  const [reasons, setReasons] = useState<Record<number, string>>({})
  const mayApprove = can('ApproveInvoices')

  const reject = (r: InvoiceRequest, own: boolean) => {
    const reason = (reasons[r.id] ?? '').trim()
    if (!own && !reason) return void run(() => Promise.reject(new Error('Enter a reason for rejecting')))
    void run(() => api.billing.rejectRequest(r.id, reason), own ? 'Invoice request withdrawn' : 'Invoice request rejected')
  }

  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <h3>Invoices awaiting approval</h3>
      <Loader data={list.data} error={list.error}>
        {rows => rows.length === 0 ? <p className="calc" style={{ margin: 0 }}>Nothing waiting. Requested invoices appear here until a second user approves them.</p> : (
          <div className="scroll">
            <table className="stack">
              <thead><tr><th>File no.</th><th>Invoice</th><th className="n">Amount (USD)</th><th>Requested by</th><th /></tr></thead>
              <tbody>
                {rows.map(r => {
                  const own = r.requestedById === me?.id
                  return (
                    <tr key={r.id}>
                      <td><b>{r.fileNo}</b><br /><span className="calc">{r.client}</span></td>
                      <td>{requestKindLabel[r.kind]}<br /><span className="calc">{r.description}</span></td>
                      <td className="n">{f2(r.amount)}{r.kind === 'Final' && r.amount < 0 && <><br /><span className="calc">credit note</span></>}</td>
                      <td>{r.requestedBy}<br /><span className="calc">{stamp(r.requestedAt)}</span></td>
                      <td style={{ minWidth: 260 }}>
                        {own ? (
                          <div className="row" style={{ alignItems: 'center' }}>
                            <span className="calc none">Waiting for another user to approve.</span>
                            <button className="gh none" disabled={busy} onClick={() => reject(r, true)}>Withdraw</button>
                          </div>
                        ) : mayApprove ? (
                          <div className="row" style={{ alignItems: 'center' }}>
                            <button className="co none" disabled={busy} onClick={() => run(() => api.billing.approveRequest(r.id), i => `${i.invoiceNo} raised: ${usd(i.amount)}`)}>Approve</button>
                            <div><input aria-label={`Reason to reject request on ${r.fileNo}`} placeholder="Reason to reject" value={reasons[r.id] ?? ''} onChange={x => setReasons(m => ({ ...m, [r.id]: x.target.value }))} /></div>
                            <button className="gh none" disabled={busy} onClick={() => reject(r, false)}>Reject</button>
                          </div>
                        ) : <span className="calc">Waiting for finance or a manager.</span>}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Loader>
      <p className="note">The invoice is numbered and its journal posted when it is approved, using the figures on that day.</p>
    </div>
  )
}
