import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useSearchParams } from 'react-router'
import { api } from '../api/client'
import type { AdvanceBasis, BagSizeOption, FileTariff, FileTariffRates, TariffDefaults, TariffableFile } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { day, usd } from '../lib/format'

type Num<T> = { [K in keyof T]: T[K] extends number ? K : never }[keyof T]

/** One labelled number input bound to a key of a rates object. */
function NumField<T extends object>({ obj, set, k, label, step = '0.01', min = '0', max, disabled, note }: {
  obj: T; set: (t: T) => void; k: Num<T>; label: string; step?: string; min?: string; max?: string; disabled?: boolean; note?: ReactNode
}) {
  const v = obj[k] as unknown as number
  return (
    <div>
      <label htmlFor={String(k)}>{label}</label>
      <input id={String(k)} type="number" step={step} min={min} max={max} required disabled={disabled} value={Number.isFinite(v) ? v : ''}
        onChange={e => set({ ...obj, [k]: e.target.value === '' ? NaN : Number(e.target.value) })} />
      {note && <span className="calc">{note}</span>}
    </div>
  )
}
const invalid = (o?: object) => !o || Object.values(o).some(v => typeof v === 'number' && !Number.isFinite(v))
const ratesOf = (t: FileTariffRates): FileTariffRates => ({
  handlingRate: t.handlingRate, advancePct: t.advancePct, advanceBasis: t.advanceBasis, trueUp: t.trueUp,
  storageRate: t.storageRate, freeDays: t.freeDays, tolerancePct: t.tolerancePct, defaultBagSizeId: t.defaultBagSizeId,
})

type Editing = { mode: 'new'; fileNo: string } | { mode: 'edit'; fileNo: string } | null

export default function TariffsPage() {
  const tariffs = useApi(api.tariffs.list)
  const available = useApi(api.tariffs.available)
  const lookups = useApi(api.lookups)
  const defaults = useApi(api.tariffs.defaults)
  const canEdit = useAuth().can('ManageTariffs')
  const [params, setParams] = useSearchParams()
  const [filter, setFilter] = useState<'active' | 'inactive' | 'all'>('active')
  const formRef = useRef<HTMLDivElement>(null)

  const editing: Editing = params.get('new') !== null ? { mode: 'new', fileNo: params.get('new') ?? '' }
    : params.get('file') ? { mode: 'edit', fileNo: params.get('file')! } : null
  const open = (e: Editing) => {
    setParams(e === null ? {} : e.mode === 'new' ? { new: e.fileNo } : { file: e.fileNo })
    requestAnimationFrame(() => formRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' }))
  }

  const rows = (tariffs.data ?? []).filter(t => filter === 'all' || (filter === 'active' ? t.isActive : !t.isActive))
  const counts = { active: (tariffs.data ?? []).filter(t => t.isActive).length, inactive: (tariffs.data ?? []).filter(t => !t.isActive).length }
  const sizes = lookups.data?.bagSizes ?? []

  return (
    <>
      <PageHeader title="Tariffs" sub="Each file has its own tariff: the rates billing, storage and the dispatch tolerance use. A tariff turns inactive automatically once its file is fully dispatched." />

      <div className="card">
        <div className="row between" style={{ alignItems: 'end' }}>
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Tariff register</h3>
          <div style={{ flex: '0 1 220px' }}>
            <label htmlFor="tfl" className="sr">Show</label>
            <select id="tfl" value={filter} onChange={e => setFilter(e.target.value as typeof filter)}>
              <option value="active">Active ({counts.active})</option>
              <option value="inactive">Inactive ({counts.inactive})</option>
              <option value="all">All tariffs</option>
            </select>
          </div>
          {canEdit && <button className="co none" disabled={(available.data ?? []).length === 0} title={(available.data ?? []).length === 0 ? 'Every file already has a tariff' : undefined}
            onClick={() => open({ mode: 'new', fileNo: '' })}>New tariff</button>}
        </div>
        {(available.data ?? []).length > 0 && (
          <p className="calc" style={{ margin: '10px 0 0' }}>
            <Pill tone="warn">{available.data!.length} without tariff</Pill> {available.data!.map(f => f.fileNo).join(', ')}: no invoices can be raised for {available.data!.length > 1 ? 'these files' : 'this file'} until a tariff exists.
          </p>
        )}
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={tariffs.data} error={tariffs.error}>
            {() => (
              <table className="stack">
                <thead><tr><th>File no.</th><th>Customer</th><th>Vessel</th><th>Product</th><th className="n">Handling /MT</th><th className="n">Advance</th><th className="n">Storage /MT/day</th><th className="n">Free days</th><th>Bag size</th><th>Status</th><th /></tr></thead>
                <tbody>
                  {rows.map(t => (
                    <tr key={t.fileNo} style={{ opacity: t.isActive ? 1 : 0.65 }}>
                      <td><b>{t.fileNo}</b></td><td>{t.client}</td><td>{t.vessel}<br /><span className="calc">{t.voyage}</span></td><td>{t.product}</td>
                      <td className="n">{usd(t.handlingRate)}</td><td className="n">{t.advancePct}%</td><td className="n">{usd(t.storageRate)}</td><td className="n">{t.freeDays}</td>
                      <td>{t.defaultBagSize}</td>
                      <td>{t.isActive ? <Pill tone="ok">Active</Pill> : <><Pill>Inactive</Pill><br /><span className="calc">Fully dispatched {day(t.inactivatedOn)}</span></>}</td>
                      <td><button className="gh" onClick={() => open({ mode: 'edit', fileNo: t.fileNo })}>{t.isActive && canEdit ? 'Edit' : 'View'}</button></td>
                    </tr>
                  ))}
                  {rows.length === 0 && <tr><td colSpan={11}>No {filter === 'all' ? '' : filter} tariffs.</td></tr>}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
      </div>

      <div ref={formRef}>
        {editing?.mode === 'new' && defaults.data && (
          <NewTariffForm key={`new-${editing.fileNo}`} files={available.data ?? []} preselect={editing.fileNo} defaults={defaults.data} sizes={sizes} onClose={() => open(null)} />
        )}
        {editing?.mode === 'edit' && tariffs.data && (() => {
          const t = tariffs.data.find(x => x.fileNo === editing.fileNo)
          return t ? <EditTariffForm key={`edit-${t.fileNo}`} t={t} sizes={sizes} canEdit={canEdit} onClose={() => open(null)} />
            : <div className="card mt calc">{editing.fileNo} has no tariff yet. {canEdit && <button className="link" onClick={() => open({ mode: 'new', fileNo: editing.fileNo })}>Create it</button>}</div>
        })()}
      </div>

      <DefaultsCard sizes={sizes} />
    </>
  )
}

/** The rate fields shared by the new and edit forms. */
function RateFields({ t, setT, sizes, lockAdvance, lockRate }: {
  t: FileTariffRates; setT: (t: FileTariffRates) => void; sizes: BagSizeOption[]; lockAdvance?: boolean; lockRate?: boolean
}) {
  return (
    <>
      <h3 style={{ marginTop: 14, fontSize: 15 }}>Handling</h3>
      <div className="row">
        <NumField obj={t} set={setT} k="handlingRate" label="Handling rate (USD per MT)" disabled={lockRate} />
        <NumField obj={t} set={setT} k="advancePct" label="Advance billing %" step="1" min="1" max="99" disabled={lockAdvance} />
        <div>
          <label htmlFor="tb">Advance basis</label>
          <select id="tb" value={t.advanceBasis} disabled={lockAdvance} onChange={e => setT({ ...t, advanceBasis: e.target.value as AdvanceBasis })}>
            <option value="Manifest">Manifested quantity</option>
            <option value="Discharged">Discharged quantity</option>
          </select>
        </div>
        <div>
          <label htmlFor="tt">Final invoice</label>
          <select id="tt" value={t.trueUp ? '1' : '0'} disabled={lockRate} onChange={e => setT({ ...t, trueUp: e.target.value === '1' })}>
            <option value="1">Balance + true-up of advance</option>
            <option value="0">Balance on actual only</option>
          </select>
        </div>
      </div>
      <h3 style={{ marginTop: 14, fontSize: 15 }}>Storage, dispatch and bagging</h3>
      <div className="row">
        <NumField obj={t} set={setT} k="storageRate" label="Storage (USD per MT per day)" />
        <NumField obj={t} set={setT} k="freeDays" label="Free storage days" step="1" />
        <NumField obj={t} set={setT} k="tolerancePct" label="Dispatch tolerance %" step="0.1" />
        <div>
          <label htmlFor="tbag">Default bag size</label>
          <select id="tbag" value={t.defaultBagSizeId} onChange={e => setT({ ...t, defaultBagSizeId: Number(e.target.value) })}>
            {sizes.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select>
        </div>
      </div>
    </>
  )
}

function FileHeader({ f }: { f: { client: string; vessel: string; voyage: string; product: string } | undefined }) {
  return (
    <>
      <div><label htmlFor="tc">Customer</label><input id="tc" value={f?.client ?? ''} readOnly tabIndex={-1} placeholder="Filled from the file" /></div>
      <div><label htmlFor="tv">Vessel / voyage</label><input id="tv" value={f ? `${f.vessel} · ${f.voyage}` : ''} readOnly tabIndex={-1} placeholder="Filled from the file" /></div>
      <div><label htmlFor="tp">Product</label><input id="tp" value={f?.product ?? ''} readOnly tabIndex={-1} placeholder="Filled from the file" /></div>
    </>
  )
}

function NewTariffForm({ files, preselect, defaults, sizes, onClose }: {
  files: TariffableFile[]; preselect: string; defaults: TariffDefaults; sizes: BagSizeOption[]; onClose: () => void
}) {
  const { run, busy } = useAction()
  const [fileNo, setFileNo] = useState(files.some(f => f.fileNo === preselect) ? preselect : '')
  const [t, setT] = useState<FileTariffRates>(ratesOf(defaults))
  const f = files.find(x => x.fileNo === fileNo)

  const create = async () => {
    if (await run(() => api.tariffs.create(fileNo, t), r => `Tariff created for ${r.fileNo} (${r.client})`)) onClose()
  }

  return (
    <form className="card mt" style={{ borderColor: 'var(--coral)', maxWidth: 900 }} onSubmit={e => { e.preventDefault(); void create() }}>
      <h3>New tariff</h3>
      <p className="calc" style={{ marginTop: -6 }}>Choose a file; its customer, vessel and product fill in. Rates start from the defaults below; change them to what was agreed with the client.</p>
      <div className="row">
        <div style={{ flex: '1 1 220px' }}>
          <label htmlFor="tnf">File no. *</label>
          <select id="tnf" value={fileNo} onChange={e => setFileNo(e.target.value)} required>
            <option value="">Choose a file without a tariff…</option>
            {files.map(x => <option key={x.fileNo} value={x.fileNo}>{x.fileNo} · {x.vessel} · {x.client}</option>)}
          </select>
        </div>
        <FileHeader f={f} />
      </div>
      <RateFields t={t} setT={setT} sizes={sizes} />
      <div className="row" style={{ marginTop: 14 }}>
        <button type="submit" className="co" disabled={busy || !fileNo || invalid(t)}>Create tariff</button>
        <button type="button" className="gh" onClick={onClose}>Cancel</button>
      </div>
    </form>
  )
}

function EditTariffForm({ t: initial, sizes, canEdit, onClose }: { t: FileTariff; sizes: BagSizeOption[]; canEdit: boolean; onClose: () => void }) {
  const { run, busy } = useAction()
  const [t, setT] = useState<FileTariffRates>(ratesOf(initial))
  useEffect(() => setT(ratesOf(initial)), [initial])
  const editable = canEdit && initial.isActive

  return (
    <form className="card mt" style={{ borderColor: editable ? 'var(--coral)' : undefined, maxWidth: 900 }}
      onSubmit={e => { e.preventDefault(); void run(() => api.tariffs.update(initial.fileNo, t), `Tariff saved for ${initial.fileNo}`) }}>
      <div className="row between" style={{ alignItems: 'baseline' }}>
        <h3 style={{ flex: '1 1 auto' }}>Tariff · <span className="mono">{initial.fileNo}</span></h3>
        <span className="calc none">Created {day(initial.createdAt)}{initial.createdBy ? ` by ${initial.createdBy}` : ''}</span>
      </div>
      <div className="row"><FileHeader f={initial} /></div>
      {!initial.isActive && <p className="calc" style={{ marginTop: 10 }}><Pill>Inactive</Pill> The file was fully dispatched on {day(initial.inactivatedOn)}. The tariff is closed for changes; its rates still apply to any invoice the file still needs.</p>}
      {initial.isActive && (initial.advanceRaised || initial.finalRaised) && (
        <p className="calc" style={{ marginTop: 10 }}>
          <Pill tone="warn">Invoiced</Pill> {initial.finalRaised
            ? 'Final billing is raised: handling rate, advance % and true-up are fixed. Storage rates can still change.'
            : 'The advance is invoiced: the advance % and basis are fixed. A changed handling rate is corrected in the final invoice.'}
        </p>
      )}
      <fieldset disabled={!editable} style={{ border: 0, padding: 0, margin: 0 }}>
        <RateFields t={t} setT={setT} sizes={sizes} lockAdvance={initial.advanceRaised} lockRate={initial.finalRaised} />
      </fieldset>
      <div className="row" style={{ marginTop: 14 }}>
        {editable && <button type="submit" disabled={busy || invalid(t)}>Save tariff</button>}
        <button type="button" className="gh" onClick={onClose}>Close</button>
      </div>
      {editable && <p className="note">Storage rate and free days apply to the whole stay of the cargo, including days already accrued but not yet invoiced.</p>}
    </form>
  )
}

function DefaultsCard({ sizes }: { sizes: BagSizeOption[] }) {
  const { data, error } = useApi(api.tariffs.defaults)
  const canEdit = useAuth().can('ManageTariffs')
  const { run, busy } = useAction()
  const [d, setD] = useState<TariffDefaults>()
  useEffect(() => { if (data) setD(data) }, [data])

  return (
    <Loader data={d} error={error}>
      {s => (
        <form className="card mt" style={{ maxWidth: 900 }} onSubmit={e => { e.preventDefault(); void run(() => api.tariffs.saveDefaults(s), 'Defaults saved; new tariffs start from them') }}>
          <h3>Defaults for new tariffs</h3>
          <p className="calc" style={{ marginTop: -6 }}>A new tariff starts with these rates. Changing them does not change existing tariffs.</p>
          <fieldset disabled={!canEdit} style={{ border: 0, padding: 0, margin: 0 }}>
            <div className="row">
              <NumField obj={s} set={setD} k="handlingRate" label="Handling rate (USD per MT)" />
              <NumField obj={s} set={setD} k="advancePct" label="Advance billing %" step="1" min="1" max="99" />
              <div>
                <label htmlFor="db">Advance basis</label>
                <select id="db" value={s.advanceBasis} onChange={e => setD({ ...s, advanceBasis: e.target.value as AdvanceBasis })}>
                  <option value="Manifest">Manifested quantity</option>
                  <option value="Discharged">Discharged quantity</option>
                </select>
              </div>
              <div>
                <label htmlFor="dt">Final invoice</label>
                <select id="dt" value={s.trueUp ? '1' : '0'} onChange={e => setD({ ...s, trueUp: e.target.value === '1' })}>
                  <option value="1">Balance + true-up of advance</option>
                  <option value="0">Balance on actual only</option>
                </select>
              </div>
            </div>
            <div className="row" style={{ marginTop: 10 }}>
              <NumField obj={s} set={setD} k="storageRate" label="Storage (USD per MT per day)" />
              <NumField obj={s} set={setD} k="freeDays" label="Free storage days" step="1" />
              <NumField obj={s} set={setD} k="tolerancePct" label="Dispatch tolerance %" step="0.1" />
              <div>
                <label htmlFor="dbag">Default bag size</label>
                <select id="dbag" value={s.defaultBagSizeId} onChange={e => setD({ ...s, defaultBagSizeId: Number(e.target.value) })}>
                  {sizes.map(x => <option key={x.id} value={x.id}>{x.name}</option>)}
                </select>
              </div>
            </div>
            <h3 style={{ marginTop: 18 }}>Company direct-cost rates (vessel P&amp;L)</h3>
            <div className="row">
              <NumField obj={s} set={setD} k="dischargeLabourPerMt" label="Discharge labour (USD per MT)" />
              <NumField obj={s} set={setD} k="baggingLabourPerBag" label="Bagging labour (USD per bag)" />
              <NumField obj={s} set={setD} k="rebaggingLabourPerBag" label="Rebagging labour (USD per bag)" />
            </div>
          </fieldset>
          {canEdit && <div className="row" style={{ marginTop: 14 }}><button type="submit" disabled={busy || invalid(s)}>Save defaults</button></div>}
        </form>
      )}
    </Loader>
  )
}
