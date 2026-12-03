import { useEffect, useState, type ReactNode } from 'react'
import { useSearchParams } from 'react-router'
import { api } from '../api/client'
import type { AdvanceBasis, BagSizeOption, FileTariffRates, TariffDefaults } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'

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

export default function TariffsPage() {
  const files = useApi(api.tariffs.files)
  const lookups = useApi(api.lookups)
  const [params, setParams] = useSearchParams()
  const fileNo = params.get('file') ?? files.data?.[0]?.fileNo ?? ''
  const sizes = lookups.data?.bagSizes ?? []

  return (
    <>
      <PageHeader title="Tariffs" sub="Rates are agreed per file. Billing, storage and the dispatch tolerance always use the selected file's rates; the defaults below are copied into each new file." />
      <Loader data={files.data} error={files.error}>
        {list => list.length === 0 ? <div className="card calc">No files yet.</div> : (
          <FileTariffCard key={fileNo} fileNo={fileNo} files={list} sizes={sizes} onPick={n => setParams({ file: n })} />
        )}
      </Loader>
      <DefaultsCard sizes={sizes} />
    </>
  )
}

function FileTariffCard({ fileNo, files, sizes, onPick }: {
  fileNo: string; files: Awaited<ReturnType<typeof api.tariffs.files>>; sizes: BagSizeOption[]; onPick: (n: string) => void
}) {
  const canEdit = useAuth().can('ManageTariffs')
  const { run, busy } = useAction()
  const file = files.find(f => f.fileNo === fileNo) ?? files[0]
  const [t, setT] = useState<FileTariffRates>(file)
  useEffect(() => setT(file), [file])

  const save = () => run(() => api.tariffs.saveFile(file.fileNo, {
    handlingRate: t.handlingRate, advancePct: t.advancePct, advanceBasis: t.advanceBasis, trueUp: t.trueUp,
    storageRate: t.storageRate, freeDays: t.freeDays, tolerancePct: t.tolerancePct, defaultBagSizeId: t.defaultBagSizeId,
  }), `Tariff saved for ${file.fileNo}`)

  return (
    <form className="card" style={{ maxWidth: 860 }} onSubmit={e => { e.preventDefault(); void save() }}>
      <h3>Tariff for a file</h3>
      <div className="row">
        <div style={{ flex: '1 1 220px' }}>
          <label htmlFor="tf">File no.</label>
          <select id="tf" value={file.fileNo} onChange={e => onPick(e.target.value)}>
            {files.map(f => <option key={f.fileNo} value={f.fileNo}>{f.fileNo} · {f.vessel} · {f.client}</option>)}
          </select>
        </div>
        <div><label htmlFor="tc">Customer</label><input id="tc" value={file.client} readOnly tabIndex={-1} /></div>
        <div><label htmlFor="tv">Vessel / voyage</label><input id="tv" value={`${file.vessel} · ${file.voyage}`} readOnly tabIndex={-1} /></div>
        <div><label htmlFor="tp">Product</label><input id="tp" value={file.product} readOnly tabIndex={-1} /></div>
      </div>
      {(file.advanceRaised || file.finalRaised) && (
        <p className="calc" style={{ marginTop: 10 }}>
          <Pill tone="warn">Invoiced</Pill> {file.finalRaised
            ? 'Final billing is raised: handling rate, advance % and true-up are fixed. Storage rates can still change.'
            : 'The advance is invoiced: the advance % and basis are fixed. A changed handling rate is corrected in the final invoice.'}
        </p>
      )}
      <fieldset disabled={!canEdit} style={{ border: 0, padding: 0, margin: '6px 0 0' }}>
        <h3 style={{ marginTop: 14, fontSize: 15 }}>Handling</h3>
        <div className="row">
          <NumField obj={t} set={setT} k="handlingRate" label="Handling rate (USD per MT)" disabled={file.finalRaised} />
          <NumField obj={t} set={setT} k="advancePct" label="Advance billing %" step="1" min="1" max="99" disabled={file.advanceRaised} />
          <div>
            <label htmlFor="tb">Advance basis</label>
            <select id="tb" value={t.advanceBasis} disabled={file.advanceRaised} onChange={e => setT({ ...t, advanceBasis: e.target.value as AdvanceBasis })}>
              <option value="Manifest">Manifested quantity</option>
              <option value="Discharged">Discharged quantity</option>
            </select>
          </div>
          <div>
            <label htmlFor="tt">Final invoice</label>
            <select id="tt" value={t.trueUp ? '1' : '0'} disabled={file.finalRaised} onChange={e => setT({ ...t, trueUp: e.target.value === '1' })}>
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
      </fieldset>
      {canEdit
        ? <div className="row" style={{ marginTop: 14 }}><button type="submit" disabled={busy || invalid(t)}>Save tariff for {file.fileNo}</button></div>
        : <p className="calc">View only: tariffs are changed by the operations manager.</p>}
      <p className="note">Storage rate and free days apply to the whole stay of the cargo, including days already accrued but not yet invoiced.</p>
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
        <form className="card mt" style={{ maxWidth: 860 }} onSubmit={e => { e.preventDefault(); void run(() => api.tariffs.saveDefaults(s), 'Defaults saved; they apply to files opened from now on') }}>
          <h3>Defaults for new files</h3>
          <p className="calc" style={{ marginTop: -6 }}>Copied into each file when it is opened. Changing them does not change existing files.</p>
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
