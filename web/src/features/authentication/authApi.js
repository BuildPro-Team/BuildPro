export class AuthError extends Error {
  constructor(status = 0, code = 'NETWORK', retryAfter = null) {
    super(messageFor(status, code))
    this.name = 'AuthError'
    this.status = status
    this.code = code
    this.retryAfter = retryAfter
  }
}

export function messageFor(status, code) {
  if (code === 'HTTPS_REQUIRED') return 'Sign-in requires a trusted HTTPS connection. Contact your administrator.'
  if (status === 401) return code === 'AUTH_INVALID_CREDENTIALS'
    ? 'The email or password is incorrect, or this account cannot sign in.' : 'Your session has ended. Please sign in again.'
  if (status === 403) return 'You do not have permission to perform this action.'
  if (status === 429) return 'Too many sign-in attempts. Please wait before trying again.'
  if (status === 503) return 'Sign-in is temporarily unavailable. Please try again later.'
  if (code === 'AUTH_CSRF_INVALID') return 'The security check expired. Please try again.'
  if (status >= 400 && status < 500) return 'The request could not be accepted. Check your details and try again.'
  return 'BuildPro could not be reached. Check your connection and try again.'
}

export function validateCredentials(email, password) {
  const errors = {}
  if (!email.trim() || email.length > 254 || !/^[^\s@]+@[^\s@]+$/.test(email.trim())) errors.email = 'Enter a valid email address (up to 254 characters).'
  if (!password.length || password.length > 1024) errors.password = 'Enter your password (up to 1024 characters).'
  return errors
}

export function currentSession(body) {
  const user = body?.user
  const session = body?.session
  if (!user || typeof user.id !== 'string' || typeof user.fullName !== 'string'
    || !(user.organizationId === null || typeof user.organizationId === 'string')
    || !Array.isArray(user.roles) || !user.roles.every(role => typeof role === 'string')
    || !session || !Number.isFinite(Date.parse(session.absoluteExpiresAtUtc)) || !Number.isFinite(Date.parse(session.idleExpiresAtUtc))) {
    throw new AuthError(503, 'INVALID_RESPONSE')
  }
  return {
    user: { id: user.id, fullName: user.fullName, organizationId: user.organizationId, roles: [...user.roles] },
    session: { absoluteExpiresAtUtc: session.absoluteExpiresAtUtc, idleExpiresAtUtc: session.idleExpiresAtUtc },
  }
}

// Authentication always uses the Web origin. The public health endpoint's configurable
// HTTP development URL is deliberately not used for credentials.
export function createAuthApi({ fetchImpl = globalThis.fetch, origin = globalThis.location?.origin } = {}) {
  let csrf = null
  async function request(path, { method = 'GET', body, signal, csrfRequired = false } = {}) {
    if (!origin || new URL(origin).protocol !== 'https:') throw new AuthError(0, 'HTTPS_REQUIRED')
    const headers = { Accept: 'application/json' }
    if (body !== undefined) headers['Content-Type'] = 'application/json'
    if (csrfRequired) headers['X-CSRF-TOKEN'] = csrf
    let response
    try {
      response = await fetchImpl(`${origin}/api/v1${path}`, {
        method, headers, credentials: 'same-origin', cache: 'no-store', redirect: 'error',
        signal: signal ? AbortSignal.any([signal, AbortSignal.timeout(12000)]) : AbortSignal.timeout(12000),
        ...(body !== undefined ? { body: JSON.stringify(body) } : {}),
      })
    } catch (error) {
      if (signal?.aborted) throw error
      throw new AuthError()
    }
    if (!response.ok) {
      let code
      try { code = (await response.json()).code } catch { /* Never echo an untrusted error body. */ }
      if (code === 'AUTH_CSRF_INVALID') csrf = null
      const retry = response.headers.get('Retry-After')
      throw new AuthError(response.status, code, /^\d+$/.test(retry ?? '') ? Math.min(Number(retry), 3600) : null)
    }
    if (response.status === 204) return null
    try { return await response.json() } catch { throw new AuthError(503, 'INVALID_RESPONSE') }
  }
  async function bootstrap(signal) {
    const body = await request('/auth/csrf', { signal })
    if (typeof body?.requestToken !== 'string' || !body.requestToken) throw new AuthError(503, 'INVALID_RESPONSE')
    csrf = body.requestToken
  }
  return {
    me: async signal => currentSession(await request('/me', { signal })),
    async login(email, password, signal) {
      await bootstrap(signal)
      const current = currentSession(await request('/auth/login', { method: 'POST', body: { email, password }, signal, csrfRequired: true }))
      csrf = null // Anonymous request tokens cannot be used after identity rebinding.
      return current
    },
    async logout(signal) {
      await bootstrap(signal) // Always use the current (possibly anonymous) identity binding.
      await request('/auth/logout', { method: 'POST', signal, csrfRequired: true })
      csrf = null
    },
  }
}
