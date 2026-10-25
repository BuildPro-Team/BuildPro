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
  constructor(api, intent = logoutIntent()) {
    this.#api = api
    this.#intent = intent
    this.state = { status: 'checking', current: null, pending: false, error: null, logoutPending: intent.pending(), retryAt: 0 }
  }
  subscribe = listener => { this.#listeners.add(listener); return () => this.#listeners.delete(listener) }
  snapshot = () => this.state
  #set(next) {
    if (this.#disposed) return
    this.state = { ...this.state, ...next }
    for (const listener of this.#listeners) listener()
  }
  #start(next) { this.#request?.abort(); this.#request = new AbortController(); const revision = ++this.#revision; this.#set(next); return { revision, signal: this.#request.signal } }
  async restore() {
    if (this.#intent.pending()) { this.hideForLogout(); return }
    const { revision, signal } = this.#start({ status: 'checking', current: null, pending: false, error: null })
    try {
      const current = await this.#api.me(signal)
      if (revision === this.#revision) {
        this.#sessionConfirmed = true
        this.#set({ status: 'authenticated', current, error: null, logoutPending: false })
      }
    } catch (error) {
      if (revision !== this.#revision || signal.aborted) return
      // An initial /me 401 is normal: HttpOnly cookies do not reveal whether a
      // previous session existed. Only a confirmed session can end in this page.
      const endedSession = this.#sessionConfirmed
      if (error.status === 401) this.#sessionConfirmed = false
      this.#set({ status: error.status === 401 ? 'anonymous' : 'unavailable', current: null,
        error: error.status === 401 && !endedSession ? null : error })
    }
  }
  async login(email, password) {
    if (this.state.pending || Date.now() < this.state.retryAt) return false
    const { revision, signal } = this.#start({ pending: true, error: null })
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
    this.#request?.abort(); ++this.#revision
    this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: true,
      error: new AuthError(0, 'LOGOUT_UNCONFIRMED') })
  }
  confirmExternalLogout() {
    this.#sessionConfirmed = false
    this.#intent.set(false, { persist: false })
    this.#request?.abort(); ++this.#revision
    this.#set({ status: 'anonymous', current: null, pending: false, logoutPending: false, error: null })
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
  cancel() { this.#request?.abort(); ++this.#revision }
  dispose() { this.#disposed = true; this.#request?.abort(); ++this.#revision; this.#listeners.clear() }
}
