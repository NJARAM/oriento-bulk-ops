import { createContext, useCallback, useContext, useMemo, useRef, useState, type ReactNode } from 'react'

interface AppState {
  /** Bumps whenever data changes, so every mounted page reloads. */
  version: number
  changed: () => void
  toast: (message: string, bad?: boolean) => void
}

const Ctx = createContext<AppState | null>(null)

export function AppProvider({ children }: { children: ReactNode }) {
  const [version, setVersion] = useState(0)
  const [msg, setMsg] = useState<{ text: string; bad: boolean; on: boolean }>({ text: '', bad: false, on: false })
  const timer = useRef<number>(undefined)

  const toast = useCallback((text: string, bad = false) => {
    setMsg({ text, bad, on: true })
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setMsg(m => ({ ...m, on: false })), bad ? 5000 : 2800)
  }, [])
  const changed = useCallback(() => setVersion(v => v + 1), [])
  const value = useMemo(() => ({ version, changed, toast }), [version, changed, toast])

  return (
    <Ctx value={value}>
      {children}
      <div className={`toast${msg.on ? ' on' : ''}${msg.bad ? ' bad' : ''}`} role="status" aria-live="polite">{msg.text}</div>
    </Ctx>
  )
}

export function useApp() {
  const v = useContext(Ctx)
  if (!v) throw new Error('useApp must be used inside AppProvider')
  return v
}
