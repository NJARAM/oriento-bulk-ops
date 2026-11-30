import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, AUTH_EVENT } from '../api/client'
import type { Me, Permission } from '../api/types'

interface AuthState {
  /** undefined while the session is being checked; null when signed out. */
  me: Me | null | undefined
  login: (username: string, password: string) => Promise<Me>
  logout: () => Promise<void>
  setMe: (me: Me) => void
  can: (p: Permission) => boolean
}

const Ctx = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [me, setMe] = useState<Me | null | undefined>(undefined)

  useEffect(() => {
    api.auth.me().then(setMe).catch(e => setMe(e instanceof ApiError && e.status === 401 ? null : null))
    const onAuth = (e: Event) => {
      const kind = (e as CustomEvent<string>).detail
      if (kind === 'signed-out') setMe(null)
      if (kind === 'must-change') setMe(m => (m ? { ...m, mustChangePassword: true } : m))
    }
    window.addEventListener(AUTH_EVENT, onAuth)
    return () => window.removeEventListener(AUTH_EVENT, onAuth)
  }, [])

  const login = useCallback(async (u: string, p: string) => {
    const m = await api.auth.login(u, p)
    setMe(m)
    return m
  }, [])
  const logout = useCallback(async () => {
    try { await api.auth.logout() } finally { setMe(null) }
  }, [])
  const can = useCallback((p: Permission) => !!me?.permissions.includes(p), [me])

  const value = useMemo(() => ({ me, login, logout, setMe, can }), [me, login, logout, can])
  return <Ctx value={value}>{children}</Ctx>
}

export function useAuth() {
  const v = useContext(Ctx)
  if (!v) throw new Error('useAuth must be used inside AuthProvider')
  return v
}

export const roleLabel: Record<string, string> = {
  Admin: 'Administrator', OperationsManager: 'Operations manager', DocumentationOfficer: 'Documentation officer',
  StoresClerk: 'Stores clerk', DispatchClerk: 'Dispatch clerk', Supervisor: 'Supervisor', FinanceOfficer: 'Finance officer', Client: 'Client',
}
