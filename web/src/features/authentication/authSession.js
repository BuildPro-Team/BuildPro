import { AuthError } from './authApi.js'

const logoutKey = 'buildpro.logoutPending'
export function logoutIntent(storage) {
  if (arguments.length === 0) { try { storage = globalThis.localStorage } catch { storage = undefined } }
  let memory = false
  return {
    pending() { try { return memory || storage?.getItem(logoutKey) === '1' } catch { return memory } },
    set(value, { persist = true } = {}) { memory = value; if (!persist) return; try { if (value) storage?.setItem(logoutKey, '1'); else storage?.removeItem(logoutKey) } catch { /* Memory state still hides private content; server confirmation remains required. */ } },
    key: logoutKey,
  }
}

export class AuthSession {
  #api; #intent; #listeners = new Set(); #revision = 0; #request; #disposed = false; #sessionConfirmed = false
  #scope = new AbortController(); #generation = 0
  constructor(api, intent = logoutIntent()) {
    this.#api = api
    this.#intent = intent
    this.state = { status: 'checking', current: null, pending: false, error: null, logoutPending: intent.pending(), retryAt: 0, generation: 0 }
  }
  subscribe = listener => { this.#listeners.add(listener); return () => this.#listeners.delete(listener) }
  snapshot = () => this.state
  #set(next) {
    if (this.#disposed) return
    this.state = { ...this.state, ...next }
    for (const listener of this.#listeners) listener()
  }
  #invalidateResources() { this.#scope.abort(); this.#scope = new AbortController(); ++this.#generation; this.#api.resetCsrf?.() }
  #start(next, preserveResources = false) {
    this.#request?.abort(); this.#request = new AbortController(); const revision = ++this.#revision
    if (!preserveResources) this.#invalidateResources()
    this.#set({ ...next, generation: this.#generation }); return { revision, signal: this.#request.signal }
  }
  async restore({ background = false } = {}) {
    if (this.#intent.pending()) { this.hideForLogout(); return }
    const previous = this.state.current
    const preserve = background && this.state.status === 'authenticated'
    const { revision, signal } = this.#start({ status: preserve ? 'authenticated' : 'checking', current: preserve ? previous : null, pending: false, error: null }, preserve)
    try {
      const current = await this.#api.me(signal)
      if (revision === this.#revision) {
        const identity = value => JSON.stringify([value?.user.id, value?.user.organizationId, [...(value?.user.roles ?? [])].sort()])
        if (preserve && identity(previous) !== identity(current)) this.#invalidateResources()
        this.#sessionConfirmed = true
        this.#set({ status: 'authenticated', current, error: null, logoutPending: false, generation: this.#generation })
      }
    } catch (error) {
      if (revision !== this.#revision || signal.aborted) return
      // An initial /me 401 is normal: HttpOnly cookies do not reveal whether a
      // previous session existed. Only a confirmed session can end in this page.
      const endedSession = this.#sessionConfirmed
      if (preserve && error.status !== 401) { this.#set({ error }); return }
      if (error.status === 401) { this.#sessionConfirmed = false; this.#invalidateResources() }
      this.#set({ status: error.status === 401 ? 'anonymous' : 'unavailable', current: null,
        error: error.status === 401 && !endedSession ? null : error, generation: this.#generation })
    }
  }
  async login(email, password) {
    if (this.state.pending || Date.now() < this.state.retryAt) return false
    const { revision, signal } = this.#start({ ...(this.state.status === 'authenticated' ? { status: 'checking', current: null } : {}), pending: true, error: null })
    try {
      const current = await this.#api.login(email, password, signal)
      if (revision !== this.#revision) return false
      this.#intent.set(false)
      this.#sessionConfirmed = true
      this.#set({ status: 'authenticated', current, pending: false, error: null, logoutPending: false, retryAt: 0 })
      return true
    } catch (error) {
      if (revision === this.#revision && !signal.aborted) this.#set({ status: 'anonymous', current: null, pending: false, error, retryAt: error.retryAfter ? Date.now() + error.retryAfter * 1000 : 0 })
      return false
    }
  }
  hideForLogout(persist = true) {
    this.#sessionConfirmed = false
    this.#intent.set(true, { persist })
    this.#request?.abort(); ++this.#revision; this.#invalidateResources()
    this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: true,
      error: new AuthError(0, 'LOGOUT_UNCONFIRMED'), generation: this.#generation })
  }
  confirmExternalLogout() {
    this.#sessionConfirmed = false
    this.#intent.set(false, { persist: false })
    this.#request?.abort(); ++this.#revision; this.#invalidateResources()
    this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: false, error: null, generation: this.#generation })
  }
  async logout() {
    if (this.state.pending) return
    this.hideForLogout()
    const { revision, signal } = this.#start({ pending: true, error: null })
    try {
      await this.#api.logout(signal)
      if (revision !== this.#revision) return
      this.#intent.set(false)
      this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: false, error: null })
    } catch (error) {
      if (revision === this.#revision && !signal.aborted) this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: true, error })
    }
  }
  request = async (path, options = {}) => {
    if (this.state.status !== 'authenticated' || this.state.pending || this.#disposed) throw new DOMException('Session unavailable.', 'AbortError')
    const generation = this.#generation
    const signal = options.signal ? AbortSignal.any([options.signal, this.#scope.signal]) : this.#scope.signal
    try {
      const response = await this.#api.authenticated(path, { ...options, signal })
      if (generation !== this.#generation || signal.aborted || this.#disposed) throw new DOMException('Session changed.', 'AbortError')
      return response
    } catch (error) {
      if (generation !== this.#generation || signal.aborted || this.#disposed) throw new DOMException('Session changed.', 'AbortError')
      if (error.status === 401) await this.restore()
      throw error
    }
  }
  cancel() { this.#request?.abort(); ++this.#revision; this.#invalidateResources() }
  dispose() { this.#disposed = true; this.cancel(); this.#listeners.clear() }
}
