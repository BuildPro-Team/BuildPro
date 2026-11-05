import { useEffect, useRef, useState, useSyncExternalStore } from 'react'
import { navigate, privatePath } from '../../app/navigation.js'
import { createAuthApi } from './authApi.js'
import { AuthSession, logoutIntent } from './authSession.js'

export function useAuthSession() {
  const [intent] = useState(() => logoutIntent())
  const [model] = useState(() => new AuthSession(createAuthApi(), intent))
  const state = useSyncExternalStore(model.subscribe, model.snapshot)
  const destination = useRef(privatePath(location.pathname) ? location.pathname : '/')
  useEffect(() => {
    void model.restore()
    const revalidate = () => {
      if (document.visibilityState !== 'visible' || model.state.status !== 'authenticated') return
      const current = model.state.current.session
      const validDeadline = Math.min(Date.parse(current.idleExpiresAtUtc), Date.parse(current.absoluteExpiresAtUtc)) > Date.now()
      void model.restore({ background: validDeadline })
    }
    const signedOutElsewhere = event => {
      if (event.key !== intent.key) return
      if (event.newValue === '1') model.hideForLogout(false)
      else if (event.newValue === null) model.confirmExternalLogout()
    }
    window.addEventListener('focus', revalidate)
    document.addEventListener('visibilitychange', revalidate)
    window.addEventListener('storage', signedOutElsewhere)
    return () => {
      model.cancel()
      window.removeEventListener('focus', revalidate)
      document.removeEventListener('visibilitychange', revalidate)
      window.removeEventListener('storage', signedOutElsewhere)
    }
  }, [intent, model])
  useEffect(() => {
    const isPrivate = state.status === 'authenticated'
    const guard = () => {
      if (model.state.status === 'authenticated') {
        if (location.pathname === '/login') navigate(destination.current, { replace: true })
      } else if (model.state.status === 'anonymous') {
        if (model.state.logoutPending) destination.current = '/'
        else if (privatePath(location.pathname)) destination.current = location.pathname
        navigate('/login', { replace: true })
      }
    }
    guard()
    const pop = guard
    window.addEventListener('popstate', pop)
    let timer
    if (isPrivate) {
      const deadline = Math.min(Date.parse(state.current.session.idleExpiresAtUtc), Date.parse(state.current.session.absoluteExpiresAtUtc))
      if (deadline > Date.now()) timer = setTimeout(() => { void model.restore() }, Math.min(deadline - Date.now(), 2147483647))
    }
    return () => { clearTimeout(timer); window.removeEventListener('popstate', pop) }
  }, [state.status, state.current, model])
  return { ...state, request: model.request, login: (email, password) => model.login(email, password), logout: () => model.logout(), retry: () => model.restore() }
}
