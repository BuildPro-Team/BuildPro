import { useCallback, useEffect, useRef, useState } from 'react'

export function useProjectRead(load, initial = null, onError, refreshKey = 0) {
  const [revision, setRevision] = useState(0)
  const seeded = useRef(Boolean(initial))
  const [state, setState] = useState({ owner: load, status: initial ? 'ready' : 'loading', data: initial, error: null })
  useEffect(() => {
    if (seeded.current) { seeded.current = false; return }
    const controller = new AbortController(); let active = true
    setState({ owner: load, status: 'loading', data: null, error: null })
    Promise.resolve().then(() => load(controller.signal)).then(data => {
      if (active && !controller.signal.aborted) setState({ owner: load, status: 'ready', data, error: null })
    }, error => {
      if (active && !controller.signal.aborted && error.name !== 'AbortError') { onError?.(error); setState({ owner: load, status: 'error', data: null, error }) }
    })
    return () => { active = false; controller.abort() }
  }, [load, revision, onError, refreshKey])
  const reload = useCallback(() => { setState({ owner: load, status: 'loading', data: null, error: null }); setRevision(value => value + 1) }, [load])
  const replace = useCallback(data => setState({ owner: load, status: 'ready', data, error: null }), [load])
  const fail = useCallback(error => { onError?.(error); setState({ owner: load, status: 'error', data: null, error }) }, [load, onError])
  return {
    ...(state.owner === load ? state : { status: 'loading', data: null, error: null }),
    reload, replace, fail,
  }
}

export function useProjectWrite() {
  const [state, setState] = useState({ pending: false, error: null })
  const request = useRef(null); const mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; request.current?.abort() } }, [])
  async function run(action) {
    if (request.current) return { ok: false }
    const controller = new AbortController(); request.current = controller
    setState({ pending: true, error: null })
    try {
      const value = await action(controller.signal)
      if (!mounted.current || controller.signal.aborted) return { ok: false }
      setState({ pending: false, error: null }); return { ok: true, value }
    } catch (error) {
      if (!mounted.current || controller.signal.aborted || error.name === 'AbortError') return { ok: false }
      setState({ pending: false, error }); return { ok: false, error }
    } finally { if (request.current === controller) request.current = null }
  }
  return { ...state, run, clear: () => setState(previous => ({ ...previous, error: null })) }
}
