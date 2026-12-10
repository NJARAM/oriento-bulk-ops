import { useState } from 'react'
import { api } from '../api/client'
import type { User, UserRole } from '../api/types'
import { roleLabel, useAuth } from '../components/AuthContext'
import { Loader, PageHeader, Pill } from '../components/ui'
import { useAction, useApi } from '../hooks/useApi'
import { stamp } from '../lib/format'

const permLabel: Record<string, string> = {
  Staff: 'Operations console', ManageFiles: 'Files & documents', ConfirmInbound: 'Confirm inbound', ConfirmOutbound: 'Confirm dispatch',
  SimulateTickets: 'Simulate tickets', ApproveVariance: 'Approve variance', PostBagging: 'Bagging',
  CloseBagging: 'Close bagging', ApproveBagging: 'Approve bagging', ApproveInvoices: 'Approve invoices', ManageBilling: 'Billing', ManageCosts: 'Vessel costs', ManageTariffs: 'Tariffs', ManageUsers: 'Users',
  ManageMasterData: 'Master data', ManageSettings: 'Settings (dummy tickets)', ViewPortal: 'Client portal',
}

interface Draft { id: number | null; username: string; displayName: string; role: UserRole; clientId: number; isActive: boolean; password: string }
const blank: Draft = { id: null, username: '', displayName: '', role: 'StoresClerk', clientId: 0, isActive: true, password: '' }

export default function UsersPage() {
  const { me } = useAuth()
  const users = useApi(api.users.list)
  const roles = useApi(api.users.roles)
  const clients = useApi(api.lookups)
  const { run, busy } = useAction()
  const [draft, setDraft] = useState<Draft | null>(null)
  const [resetFor, setResetFor] = useState<User | null>(null)
  const [tempPwd, setTempPwd] = useState('')

  const save = async () => {
    if (!draft) return
    const client = draft.role === 'Client' && draft.clientId ? draft.clientId : null
    const ok = draft.id === null
      ? await run(() => api.users.create({ username: draft.username, displayName: draft.displayName, role: draft.role, clientId: client, password: draft.password }), u => `User ${u.username} created; they must change the password at first sign-in`)
      : await run(() => api.users.update(draft.id!, { displayName: draft.displayName, role: draft.role, clientId: client, isActive: draft.isActive }), u => `User ${u.username} updated`)
    if (ok) setDraft(null)
  }
  const reset = async () => {
    if (resetFor && await run(() => api.users.resetPassword(resetFor.id, tempPwd), u => `Temporary password set for ${u.username}; their sessions were ended`)) {
      setResetFor(null); setTempPwd('')
    }
  }

  const set = (p: Partial<Draft>) => draft && setDraft({ ...draft, ...p })
  const isSelf = draft?.id === me?.id

  return (
    <>
      <PageHeader title="Users & roles" sub="Each person signs in with their own account. The role decides which actions they can take; client users only see their own cargo in the portal." />
      <div className="card">
        <div className="row between">
          <h3 style={{ margin: 0, flex: '1 1 auto' }}>Accounts</h3>
          <button className="co none" onClick={() => setDraft({ ...blank })}>New user</button>
        </div>
        <div className="scroll" style={{ marginTop: 10 }}>
          <Loader data={users.data} error={users.error}>
            {list => (
              <table className="stack">
                <thead><tr><th>Username</th><th>Name</th><th>Role</th><th>Client</th><th>Status</th><th>Last sign-in</th><th /></tr></thead>
                <tbody>
                  {list.map(u => (
                    <tr key={u.id}>
                      <td className="mono">{u.username}</td><td>{u.displayName}</td><td>{roleLabel[u.role]}</td><td>{u.clientName ?? '—'}</td>
                      <td>{u.isActive ? <Pill tone="ok">Active</Pill> : <Pill>Disabled</Pill>} {u.mustChangePassword && <Pill tone="warn">Temp password</Pill>}</td>
                      <td>{stamp(u.lastLoginAt)}</td>
                      <td className="nw">
                        <button className="gh" onClick={() => setDraft({ id: u.id, username: u.username, displayName: u.displayName, role: u.role, clientId: u.clientId ?? 0, isActive: u.isActive, password: '' })}>Edit</button>{' '}
                        {u.id !== me?.id && <button className="gh" onClick={() => { setResetFor(u); setTempPwd('') }}>Reset password</button>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </Loader>
        </div>
      </div>

      {draft && (
        <div className="card mt" style={{ borderColor: 'var(--gold)', maxWidth: 760 }}>
          <h3>{draft.id === null ? 'New user' : <>Edit · <span className="mono">{draft.username}</span></>}</h3>
          <div className="row">
            <div><label htmlFor="un">Username</label><input id="un" value={draft.username} disabled={draft.id !== null} autoComplete="off" onChange={e => set({ username: e.target.value })} /></div>
            <div><label htmlFor="dn">Full name</label><input id="dn" value={draft.displayName} onChange={e => set({ displayName: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginTop: 10 }}>
            <div><label htmlFor="ro">Role</label>
              <select id="ro" value={draft.role} disabled={isSelf} onChange={e => set({ role: e.target.value as UserRole })}>
                {(roles.data ?? []).map(r => <option key={r.role} value={r.role}>{r.label}</option>)}
              </select>
            </div>
            {draft.role === 'Client' && (
              <div><label htmlFor="cl">Client</label>
                <select id="cl" value={draft.clientId || ''} onChange={e => set({ clientId: Number(e.target.value) })}>
                  <option value="">Choose a client…</option>
                  {(clients.data?.clients ?? []).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                </select>
              </div>
            )}
            {draft.id === null
              ? <div><label htmlFor="pw">Temporary password</label><input id="pw" type="password" autoComplete="new-password" minLength={10} value={draft.password} onChange={e => set({ password: e.target.value })} /></div>
              : <div><label htmlFor="ac">Status</label><select id="ac" value={draft.isActive ? '1' : '0'} disabled={isSelf} onChange={e => set({ isActive: e.target.value === '1' })}><option value="1">Active</option><option value="0">Disabled (signed out everywhere)</option></select></div>}
          </div>
          <p className="calc" style={{ marginTop: 12 }}>
            Can: {(roles.data?.find(r => r.role === draft.role)?.permissions ?? []).map(p => permLabel[p] ?? p).join(' · ')}
          </p>
          {isSelf && <p className="note">You cannot change your own role or disable yourself.</p>}
          <div className="row" style={{ marginTop: 8 }}>
            <button className="co" disabled={busy} onClick={save}>{draft.id === null ? 'Create user' : 'Save changes'}</button>
            <button className="gh" onClick={() => setDraft(null)}>Cancel</button>
          </div>
        </div>
      )}

      {resetFor && (
        <div className="card mt" style={{ borderColor: 'var(--gold)', maxWidth: 520 }}>
          <h3>Reset password · <span className="mono">{resetFor.username}</span></h3>
          <p className="calc">Set a temporary password and give it to the user. They must choose their own at next sign-in; their current sessions end now.</p>
          <label htmlFor="tp">Temporary password</label>
          <input id="tp" type="password" autoComplete="new-password" minLength={10} value={tempPwd} onChange={e => setTempPwd(e.target.value)} />
          <div className="row" style={{ marginTop: 12 }}>
            <button className="co" disabled={busy || tempPwd.length < 10} onClick={reset}>Set temporary password</button>
            <button className="gh" onClick={() => setResetFor(null)}>Cancel</button>
          </div>
        </div>
      )}

      <div className="card mt scroll">
        <h3>What each role can do</h3>
        <table className="stack">
          <thead><tr><th>Role</th><th>Permissions</th></tr></thead>
          <tbody>{(roles.data ?? []).map(r => <tr key={r.role}><td><b>{r.label}</b></td><td>{r.permissions.map(p => permLabel[p] ?? p).join(' · ')}</td></tr>)}</tbody>
        </table>
      </div>
    </>
  )
}
