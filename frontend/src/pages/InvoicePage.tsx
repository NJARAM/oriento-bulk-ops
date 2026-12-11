import { useEffect, useRef } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router'
import { api } from '../api/client'
import { Loader } from '../components/ui'
import { useApi } from '../hooks/useApi'
import { day, f2, kindLabel, stamp } from '../lib/format'

const kindTitle: Record<string, string> = {
  Advance: 'Handling advance', Final: 'Handling final', CreditNote: 'Handling credit', Storage: 'Storage', Reimbursement: 'Reimbursable costs',
}

/**
 * One invoice or credit note laid out as a document. "Print" and "Download PDF" use the browser's print dialog
 * (choose "Save as PDF" to download); the page title is set to the invoice number so the PDF is named after it.
 * Opened with ?download=1 it goes straight to that dialog.
 */
export default function InvoicePage() {
  const { invoiceNo = '' } = useParams()
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const doc = useApi(() => api.portal.invoice(invoiceNo), [invoiceNo])
  const printed = useRef(false)

  useEffect(() => {
    const before = document.title
    document.title = `${invoiceNo} · Oriento`
    return () => { document.title = before }
  }, [invoiceNo])

  useEffect(() => {
    if (doc.data && params.get('download') === '1' && !printed.current) {
      printed.current = true
      // Let the logo load before the dialog captures the page.
      window.setTimeout(() => window.print(), 300)
    }
  }, [doc.data, params])

  const download = () => { document.title = invoiceNo; window.print(); document.title = `${invoiceNo} · Oriento` }

  return (
    <>
      <div className="row between no-print" style={{ marginBottom: 16, alignItems: 'center' }}>
        <button className="gh none" onClick={() => (window.history.length > 1 ? navigate(-1) : navigate('/billing'))}>← Back</button>
        <div className="row none" style={{ gap: 8, alignItems: 'center' }}>
          <span className="calc none">To download, choose “Save as PDF” in the dialog.</span>
          <button className="gh none" disabled={!doc.data} onClick={() => window.print()}>Print</button>
          <button className="co none" disabled={!doc.data} onClick={download}>Download PDF</button>
        </div>
      </div>
      <Loader data={doc.data} error={doc.error}>
        {d => {
          const i = d.invoice
          const credit = i.kind === 'CreditNote'
          return (
            <article className="invoice-doc">
              <header className="inv-head">
                <div>
                  <img src="/oriento-logo.png" alt="Oriento" width="148" height="100" />
                  <div className="inv-from">Oriento · Bulk Operations</div>
                </div>
                <div className="inv-title">
                  <h1>{credit ? 'Credit note' : 'Invoice'}</h1>
                  <dl>
                    <dt>{credit ? 'Credit note no.' : 'Invoice no.'}</dt><dd className="mono">{i.invoiceNo}</dd>
                    <dt>Date</dt><dd>{day(i.issuedOn)}</dd>
                    <dt>File no.</dt><dd className="mono">{d.fileNo}</dd>
                    <dt>Type</dt><dd>{kindLabel[i.kind]}</dd>
                  </dl>
                </div>
              </header>

              <section className="inv-parties">
                <div>
                  <h4>Bill to</h4>
                  <b>{d.clientName}</b>{d.clientCode && <span className="calc"> ({d.clientCode})</span>}
                  {d.contactPerson && <div>Attn: {d.contactPerson}</div>}
                  {d.address && <div style={{ whiteSpace: 'pre-line' }}>{d.address}</div>}
                  {d.phone && <div>{d.phone}</div>}
                  {d.email && <div>{d.email}</div>}
                  {d.taxNumber && <div>TIN / VAT: {d.taxNumber}</div>}
                </div>
                <div>
                  <h4>Cargo</h4>
                  <div><b>{d.product}</b></div>
                  <div>{d.vessel} · voyage {d.voyage} · ETA {day(d.eta)}</div>
                  <div>BL: {d.blNos.join(', ')}</div>
                  {d.destination && <div>Destination: {d.destination}</div>}
                </div>
              </section>

              <table className="inv-lines">
                <thead><tr><th>Description</th><th className="n">Quantity (MT)</th><th className="n">Amount (USD)</th></tr></thead>
                <tbody>
                  <tr>
                    <td><b>{kindTitle[i.kind] ?? kindLabel[i.kind]}</b><br />{i.description}</td>
                    <td className="n mono">{i.basisMt ? f2(i.basisMt) : '—'}</td>
                    <td className="n mono">{f2(i.amount)}</td>
                  </tr>
                </tbody>
                <tfoot>
                  <tr><td colSpan={2} className="n">{credit ? 'Total credited' : 'Total due'} (USD)</td><td className="n mono"><b>{f2(i.amount)}</b></td></tr>
                </tfoot>
              </table>

              <footer className="inv-foot">
                {credit && <p>This credit note reduces the amount owed on file {d.fileNo}.</p>}
                <p>Amounts are in US dollars. Please quote {i.invoiceNo} with your payment.</p>
                {d.approvedBy && <p className="calc">Requested by {d.requestedBy} · approved by {d.approvedBy} on {stamp(d.approvedAt)}</p>}
              </footer>
            </article>
          )
        }}
      </Loader>
    </>
  )
}
