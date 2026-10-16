import { useCallback, useEffect, useState } from 'react'
import { getHealth } from '../services/apiClient.js'

export function useApiHealth() {
  const [requestVersion, setRequestVersion] = useState(0)
  const [state, setState] = useState({ status: 'loading', health: null, error: null })

  useEffect(() => {
    const controller = new AbortController()
    setState({ status: 'loading', health: null, error: null })

    getHealth({ signal: controller.signal })
      .then((health) => setState({ status: 'healthy', health, error: null }))
      .catch((error) => {
        if (error.name !== 'AbortError') {
          setState({
            status: 'unavailable',
            health: null,
            error: error.message || 'The BuildPro API is unavailable.',
          })
        }
      })

    return () => controller.abort()
  }, [requestVersion])

  const retry = useCallback(() => setRequestVersion((version) => version + 1), [])

  return { ...state, retry }
}
