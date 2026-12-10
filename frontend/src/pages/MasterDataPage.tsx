import { useState } from 'react'
import { api } from '../api/client'
import type { MasterRow, Permission } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { useApp } from '../components/AppContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'

type Field = { key: string; label: string; type?: 'text' | 'number' | 'email'; required?: boolean; wide?: boolean; help?: string }
type Row = MasterRow & Record<string, unknown>
interface ListApi { list: () => Promise<Row[]>; create: (r: never) => Promise<unknown>; update: (id: number, r: never) => Promise<unknown>; remove: (id: number) => Promise<void> }
interface Tab { key: string; label: string; singular: string; api: ListApi; fields: Field[]; perm: Permission; note: string }

const TABS: Tab[] = [
  {
    key: 'clients', label: 'Clients', singular: 'client', api: api.master.clients as unknown as ListApi, perm: 'ManageMasterData',
    note: 'Clients appear in the drop-down when a new file is opened, and portal users are linked to them.',
    fields: [
      { key: 'name', label: 'Client name', required: true, wide: true }, { key: 'code', label: 'Code', help: 'Short code, e.g. CLA' },
      { key: 'contactPerson', label: 'Contact person' }, { key: 'phone', label: 'Phone' }, { key: 'email', label: 'Email', type: 'email' },
      { key: 'taxNumber', label: 'TIN / VAT no.' }, { key: 'address', label: 'Address', wide: true },
    ],
  },
  {
    key: 'products', label: 'Products', singular: 'product', api: api.master.products as unknown as ListApi, perm: 'ManageMasterData',
    note: 'Products appear in the drop-down on each file.',
    fields: [{ key: 'name', label: 'Product name', required: true }, { key: 'description', label: 'Description', wide: true }],
  },
  {
    key: 'vessels', label: 'Vessels', singular: 'vessel', api: api.master.vessels as unknown as ListApi, perm: 'ManageMasterData',
    note: 'A vessel typed on a new file is added here automatically. Vessel P&L and weighbridge confirmation are by vessel.',
    fields: [{ key: 'name', label: 'Vessel name', required: true }, { key: 'imoNumber', label: 'IMO number' }],
  },
  {
    key: 'bag-sizes', label: 'Bag sizes', singular: 'bag size', api: api.master.bagSizes as unknown as ListApi, perm: 'ManageMasterData',
    note: 'Bag sizes are chosen when posting bagging and on outbound tickets. A size already used in stock keeps its weight.',
    fields: [{ key: 'name', label: 'Name', required: true, help: 'e.g. 50 kg, 1 tonne' }, { key: 'kg', label: 'Weight (kg)', type: 'number', required: true }],
  },
  {
    key: 'cost-categories', label: 'Cost categories', singular: 'cost category', api: api.master.costCategories as unknown as ListApi, perm: 'ManageCosts',
    note: 'Categories used when posting direct costs against a vessel in Vessel P&L.',
    fields: [{ key: 'name', label: 'Category name', required: true }],
  },
  {
    key: 'port-charges', label: 'Port charges', singular: 'port charge', api: api.master.portCharges as unknown as ListApi, perm: 'ManageCosts',
    note: 'Charge types offered on each line of Billing → Reimbursements (costs paid on a client’s behalf and recharged to them).',
    fields: [{ key: 'name', label: 'Port charge', required: true }],
  },
  {
    key: 'document-types', label: 'Document types', singular: 'document type', api: api.master.documentTypes as unknown as ListApi, perm: 'ManageMasterData',
    note: 'Types offered when loading a document onto a file.',
    fields: [{ key: 'name', label: 'Document type', required: true }],
  },
]

export default function MasterDataPage() {
  const [tabKey, setTabKey] = useState(TABS[0].key)
  const tab = TABS.find(t => t.key === tabKey)!
  return (
    <>
      <PageHeader title="Master data" sub="The lists everyone picks from. Entries in use cannot be deleted; deactivate them to hide them from new records." />
      <div className="row" role="tablist" style={{ gap: 6, marginBottom: 16 }}>
        {TABS.map(t => (
          <button key={t.key} role="tab" aria-selected={t.key === tabKey} className={t.key === tabKey ? '' : 'gh'} style={{ flex: '1 1 auto' }} onClick={() => setTabKey(t.key)}>
            {t.label}
          </button>
        ))}
      </div>
      <MasterList key={tab.key} tab={tab} />
    </>
  )
}

function MasterList({ tab }: { tab: Tab }) {
  const rows = useApi(tab.api.list)
  const { run, busy } = useAction()
  const { toast } = useApp()
  const canEdit = useAuth().can(tab.perm)
  const [draft, setDraft] = useState<Record<string, unknown> | null>(null)
  const [error, setError] = useState('')

  const blank = () => ({ id: null, isActive: true, ...Object.fromEntries(tab.fields.map(f => [f.key, f.type === 'number' ? '' : ''])) })
  const edit = (r: Row) => { setError(''); setDraft({ ...r }) }

  const save = async () => {
    if (!draft) return
    const missing = tab.fields.filter(f => f.required && !String(draft[f.key] ?? '').trim()).map(f => f.label)
    if (missing.length) return setError(`Enter: ${missing.join(', ')}`)
    const body = Object.fromEntries([
      ...tab.fields.map(f => [f.key, f.type === 'number' ? Number(draft[f.key]) : (String(draft[f.key] ?? '').trim() || null)]),
      ['isActive', draft.isActive !== false],
    ]) as never
    const id = draft.id as number | null
    const r = await run(() => id ? tab.api.update(id, body) : tab.api.create(body), `${cap(tab.singular)} ${id ? 'updated' : 'added'}`)
    if (r !== undefined) setDraft(null)
  }
  const toggle = (r: Row) => run(() => tab.api.update(r.id, { ...pick(r, tab.fields), isActive: !r.isActive } as never),
    `${r.name} ${r.isActive ? 'deactivated' : 'reactivated'}`)
  const remove = (r: Row) => {
    if (!window.confirm(`Delete ${tab.singular} "${r.name}"? This cannot be undone.`)) return
    void run(() => tab.api.remove(r.id), `${r.name} deleted`)
  }

  const shown = tab.fields.filter(f => f.key !== 'address')

  return (
    <>
      <div className="card">
        <div className="row between">
          <p className="calc" style={{ margin: 0, flex: '1 1 300px' }}>{tab.note}</p>
          {canEdit && <button className="co none" onClick={() => { setError(''); setDraft(blank()) }}>Add {tab.singular}</button>}
        </div>
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={rows.data} error={rows.error}>
            {list => (
              <table className="stack">
                <thead><tr>{shown.map(f => <th key={f.key} className={f.type === 'number' ? 'n' : undefined}>{f.label}</th>)}<th>Status</th><th /></tr></thead>
                <tbody>
                  {list.length === 0 && <tr><td colSpan={shown.length + 2}>None yet.</td></tr>}
                  {list.map(r => (
                    <tr key={r.id} style={{ opacity: r.isActive ? 1 : 0.6 }}>
                      {shown.map((f, i) => <td key={f.key} className={f.type === 'number' ? 'n' : undefined}>{i === 0 ? <b>{String(r[f.key] ?? '')}</b> : String(r[f.key] ?? '—')}</td>)}
                      <td>{r.isActive ? <Pill tone="ok">Active</Pill> : <Pill>Inactive</Pill>} {r.inUse && <Pill tone="info">In use</Pill>}</td>
                      <td className="nw">
                        {canEdit && <>
                          <button className="gh" onClick={() => edit(r)}>Edit</button>{' '}
                          <button className="gh" disabled={busy} onClick={() => toggle(r)}>{r.isActive ? 'Deactivate' : 'Reactivate'}</button>{' '}
                          {!r.inUse && <button className="gh" disabled={busy} onClick={() => remove(r)}>Delete</button>}
                        </>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
        {!canEdit && <p className="note">View only: your role cannot change this list.</p>}
      </div>

      {draft && (
        <div className="card mt" style={{ borderColor: 'var(--gold)', maxWidth: 760 }}>
          <h3>{draft.id ? `Edit ${tab.singular}` : `New ${tab.singular}`}</h3>
          <div className="row">
            {tab.fields.map(f => (
              <div key={f.key} style={f.wide ? { flex: '2 1 320px' } : undefined}>
                <label htmlFor={`m-${f.key}`}>{f.label}{f.required ? ' *' : ''}</label>
                <input id={`m-${f.key}`} type={f.type ?? 'text'} value={String(draft[f.key] ?? '')} placeholder={f.help}
                  onChange={e => setDraft({ ...draft, [f.key]: e.target.value })} />
              </div>
            ))}
          </div>
          <label style={{ display: 'flex', gap: 8, alignItems: 'center', marginTop: 12 }}>
            <input type="checkbox" checked={draft.isActive !== false} onChange={e => setDraft({ ...draft, isActive: e.target.checked })} /> Active
          </label>
          <p className="err" role="alert">{error}</p>
          <div className="row">
            <button className="co" disabled={busy} onClick={() => void save().catch(e => toast(String(e), true))}>{draft.id ? 'Save changes' : `Add ${tab.singular}`}</button>
            <button className="gh" onClick={() => setDraft(null)}>Cancel</button>
          </div>
        </div>
      )}
    </>
  )
}

const cap = (s: string) => s[0].toUpperCase() + s.slice(1)
const pick = (r: Row, fields: Field[]) => Object.fromEntries(fields.map(f => [f.key, r[f.key] ?? null]))
