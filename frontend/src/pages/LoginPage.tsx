import { useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { useAuth } from '../components/AuthContext'

export default function LoginPage() {
  const { me, login } = useAuth()
  const nav = useNavigate()
  const from = (useLocation().state as { from?: string } | null)?.from ?? '/'
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  if (me) return <Navigate to={me.permissions.includes('Staff') ? from : '/portal'} replace />

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError('')
    try {
      const m = await login(username, password)
      nav(m.mustChangePassword ? '/account' : m.permissions.includes('Staff') ? from : '/portal', { replace: true })
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally { setBusy(false) }
  }

  return (
    <div className="login-wrap">
      <form className="card login" onSubmit={submit}>
        <div className="login-brand"><img src="/oriento-logo.png" alt="Oriento" width="185" height="125" /><div className="brand-tag">Bulk Operations</div></div>
        <h2>Sign in</h2>
        <div style={{ marginTop: 14 }}>
          <label htmlFor="u">Username</label>
          <input id="u" autoComplete="username" autoFocus required value={username} onChange={e => setUsername(e.target.value)} />
        </div>
        <div style={{ marginTop: 10 }}>
          <label htmlFor="p">Password</label>
          <input id="p" type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} />
        </div>
        <p className="err" role="alert" style={{ minHeight: 22, margin: '10px 0' }}>{error}</p>
        <button className="co" style={{ width: '100%' }} disabled={busy}>{busy ? 'Signing in…' : 'Sign in'}</button>
        <p className="note">Accounts are created by your administrator.</p>
      </form>
    </div>
  )
}
