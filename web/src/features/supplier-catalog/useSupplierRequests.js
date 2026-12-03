import { useCallback, useEffect, useRef, useState } from 'react'

const loading = { status: 'loading', data: null, error: null }

export function useSupplierRead(load) {
  const [state, setState] = useState(loading)
  const [refresh, setRefresh] = useState(0)
  useEffect(() => {
    if (!load) return
    const controller = new AbortController()
    Promise.resolve().then(() => load(controller.signal)).then(data => {
      if (!controller.signal.aborted) setState({ load, refresh, status: 'ready', data, error: null })
    }, error => {
      if (!controller.signal.aborted && error?.name !== 'AbortError') {
        setState({ load, refresh, status: 'error', data: null, error })
      }
    })
    return () => controller.abort()
  }, [load, refresh])
  const reload = useCallback(() => setRefresh(value => value + 1), [])
  const current = state.load === load && state.refresh === refresh ? state : loading
  return { ...current, reload }
}

export function useSupplierWrite() {
  const [state, setState] = useState({ pending: false, error: null })
  const active = useRef(null)
  useEffect(() => () => active.current?.abort(), [])

  async function run(action, { success, failure } = {}) {
    if (active.current) return
    const controller = new AbortController()
    active.current = controller
    setState({ pending: true, error: null })
    let failureResult = null
    try {
      const data = await action(controller.signal)
      if (!controller.signal.aborted) success?.(data)
    } catch (error) {
      if (controller.signal.aborted || error?.name === 'AbortError') return
      failureResult = error
      setState({ pending: true, error })
      await failure?.(error, controller.signal)
    } finally {
      if (active.current === controller) active.current = null
      if (!controller.signal.aborted) setState({ pending: false, error: failureResult })
    }
  }
  return { ...state, run }
}
