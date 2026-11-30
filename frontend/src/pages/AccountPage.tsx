import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { api } from '../api/client'
import { roleLabel, useAuth } from '../components/AuthContext'
import { useApp } from '../components/AppContext'
import { PageHeader, Pill } from '../components/ui'

export default function AccountPage() {
  const { me, setMe } = useAuth()
  const { toast } = useApp()
  const nav = useNavigate()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  if (!me) return null

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (next !== confirm) return setError('The new passwords do not match.')
    setBusy(true)
    setError('')
    try {
      const forced = me.mustChangePassword
      setMe(await api.auth.changePassword(current, next))
      setCurrent(''); setNext(''); setConfirm('')
      toast('Password changed')
      if (forced) nav(me.permissions.includes('Staff') ? '/' : '/portal', { replace: true })
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally { setBusy(false) }
  }

  return (
    <>
      <PageHeader title="My account" sub={<>{me.displayName} · <span className="mono">{me.username}</span> · {roleLabel[me.role]}{me.clientName ? ` · ${me.clientName}` : ''}</>} />
      <form className="card" style={{ maxWidth: 520 }} onSubmit={submit}>
        <h3>Change password</h3>
        {me.mustChangePassword && <p className="calc"><Pill tone="warn">Required</Pill> You are using a temporary password. Choose your own to continue.</p>}
        <div><label htmlFor="cp">Current password</label><input id="cp" type="password" autoComplete="current-password" required value={current} onChange={e => setCurrent(e.target.value)} /></div>
        <div style={{ marginTop: 10 }}><label htmlFor="np">New password</label><input id="np" type="password" autoComplete="new-password" required minLength={10} value={next} onChange={e => setNext(e.target.value)} /></div>
        <div style={{ marginTop: 10 }}><label htmlFor="np2">Repeat new password</label><input id="np2" type="password" autoComplete="new-password" required value={confirm} onChange={e => setConfirm(e.target.value)} /></div>
        <p className="note">At least 10 characters, not containing your username. Changing it signs you out on other devices.</p>
        <p className="err" role="alert">{error}</p>
        <button type="submit" disabled={busy}>Change password</button>
      </form>
    </>
  )
}
