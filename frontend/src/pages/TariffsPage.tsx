import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { Tariff } from '../api/types'
import { useAuth } from '../components/AuthContext'
import { Loader, PageHeader } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'

type NumKey = { [K in keyof Tariff]: Tariff[K] extends number ? K : never }[keyof Tariff]

export default function TariffsPage() {
  const { data, error } = useApi(api.tariffs.get)
  const [t, setT] = useState<Tariff>()
  const { run, busy } = useAction()
  const canEdit = useAuth().can('ManageTariffs')
  useEffect(() => { if (data) setT(data) }, [data])

  const num = (key: NumKey, label: string, step = '0.01', min = '0', max?: string) => (
    <div>
      <label htmlFor={key}>{label}</label>
      <input id={key} type="number" step={step} min={min} max={max} required value={t?.[key] ?? ''}
        onChange={e => setT(s => s && { ...s, [key]: e.target.value === '' ? NaN : Number(e.target.value) })} />
    </div>
  )
  const invalid = !t || Object.values(t).some(v => typeof v === 'number' && !Number.isFinite(v))

  return (
    <>
      <PageHeader title="Tariffs, billing rules & cost rates" sub="Changes apply to invoices not yet raised." />
      <Loader data={t} error={error}>
        {s => (
          <form className="card" style={{ maxWidth: 760 }} onSubmit={e => { e.preventDefault(); void run(() => api.tariffs.save(s), 'Tariffs saved') }}>
            <fieldset disabled={!canEdit} style={{ border: 0, padding: 0, margin: 0 }}>
            <div className="row">
              {num('handlingRate', 'Handling rate (USD per MT)')}
              {num('advancePct', 'Advance billing %', '1', '1', '99')}
            </div>
            <div className="row" style={{ marginTop: 10 }}>
              <div>
                <label htmlFor="bs">Advance basis</label>
                <select id="bs" value={s.advanceBasis} onChange={e => setT({ ...s, advanceBasis: e.target.value as Tariff['advanceBasis'] })}>
                  <option value="Manifest">Manifested quantity</option>
                  <option value="Discharged">Discharged quantity</option>
                </select>
              </div>
              <div>
                <label htmlFor="tu">Final invoice</label>
                <select id="tu" value={s.trueUp ? '1' : '0'} onChange={e => setT({ ...s, trueUp: e.target.value === '1' })}>
                  <option value="1">Balance % on actual + true-up of advance</option>
                  <option value="0">Balance % on actual only</option>
                </select>
              </div>
            </div>
            <div className="row" style={{ marginTop: 10 }}>
              {num('storageRate', 'Storage (USD per MT per day)')}
              {num('freeDays', 'Free storage days', '1')}
              {num('tolerancePct', 'Dispatch tolerance %', '0.1')}
              {num('bagKg', 'Bag weight (kg)', '1', '1')}
            </div>
            <h3 style={{ marginTop: 18 }}>Direct cost rates (for vessel P&amp;L)</h3>
            <div className="row">
              {num('dischargeLabourPerMt', 'Discharge labour (USD per MT)')}
              {num('baggingLabourPerBag', 'Bagging labour (USD per bag)')}
              {num('rebaggingLabourPerBag', 'Rebagging labour (USD per bag)')}
            </div>
            </fieldset>
            {canEdit ? <div className="row" style={{ marginTop: 14 }}><button type="submit" disabled={busy || invalid}>Save tariffs</button></div>
              : <p className="calc">View only: tariffs are changed by the operations manager.</p>}
            <p className="note">True-up: when actual received differs from the manifest, the final invoice corrects the advance so total billed = actual received × rate. If the advance exceeded that total, the final billing is raised as a credit note.</p>
          </form>
        )}
      </Loader>
    </>
  )
}
