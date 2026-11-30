import { useCallback, useEffect, useRef, useState } from 'react'
import { useApp } from '../components/AppContext'

/**
 * Loads data for a page and reloads it whenever another action in the app reports a change
 * (see `useApp().changed()`), so badges and figures stay in step after confirmations and invoices.
 */
export function useApi<T>(load: () => Promise<T>, deps: unknown[] = []) {
  const { version } = useApp()
  const [data, setData] = useState<T>()
  const [error, setError] = useState<string>()
  const [loading, setLoading] = useState(true)
  const loadRef = useRef(load)
  loadRef.current = load

  const reload = useCallback(async () => {
    setLoading(true)
    try {
      setData(await loadRef.current())
      setError(undefined)
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e))
    } finally {
      setLoading(false)
    }
  }, [])

  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { void reload() }, [reload, version, ...deps])

  return { data, error, loading, reload }
}

/** Runs an action, toasts the outcome and signals a change. Returns the result, or undefined on failure. */
export function useAction() {
  const { toast, changed } = useApp()
  const [busy, setBusy] = useState(false)
  const run = useCallback(async <R,>(fn: () => Promise<R>, success?: string | ((r: R) => string)) => {
    setBusy(true)
    try {
      const r = await fn()
      if (success) toast(typeof success === 'function' ? success(r) : success)
      changed()
      return r
    } catch (e) {
      toast(e instanceof Error ? e.message : String(e), true)
      return undefined
    } finally {
      setBusy(false)
    }
  }, [toast, changed])
  return { run, busy }
}
