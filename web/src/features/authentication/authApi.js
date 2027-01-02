export class AuthError extends Error {
  constructor(status = 0, code = 'NETWORK', retryAfter = null, fields = []) {
    super(messageFor(status, code))
    this.name = 'AuthError'
    this.status = status
    this.code = code
    this.retryAfter = retryAfter
    this.fields = fields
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
export function createAuthApi({ fetchImpl = globalThis.fetch, origin = globalThis.location?.origin, timeoutMs = 12000 } = {}) {
  let binding = 0
  const abort = () => new DOMException('The session context changed.', 'AbortError')
  function ensureBinding(expected, signal) { signal?.throwIfAborted(); if (binding !== expected) throw abort() }
  async function request(path, { method = 'GET', body, signal, csrfToken, ifMatch, withRevision = false, problemFields = ['name', 'userId', 'expectedProjectRevision', 'requiredDate', 'taskId', 'materialId', 'requestedQuantity', 'specification', 'comments'] } = {}) {
    const target = origin && new URL(origin)
    if (!target || target.protocol !== 'https:' || target.username || target.password || target.pathname !== '/' || target.search || target.hash) throw new AuthError(0, 'HTTPS_REQUIRED')
    if (!path.startsWith('/') || path.startsWith('//') || path.includes('#')) throw new AuthError(400, 'INVALID_REQUEST')
    const headers = { Accept: 'application/json' }
    const upload = body instanceof Blob && method === 'PUT' && path.startsWith('/images/')
    if (body !== undefined) headers['Content-Type'] = upload ? body.type : 'application/json'
    if (csrfToken) headers['X-CSRF-TOKEN'] = csrfToken
    if (ifMatch) headers['If-Match'] = ifMatch
    const timeout = AbortSignal.timeout(Math.max(1, Math.min(timeoutMs, 12000)))
    const combined = signal ? AbortSignal.any([signal, timeout]) : timeout
    let response
    try {
      response = await fetchImpl(`${target.origin}/api/v1${path}`, {
        method, headers, credentials: 'same-origin', cache: 'no-store', redirect: 'error', signal: combined,
        ...(body !== undefined ? { body: upload ? body : JSON.stringify(body) } : {}),
      })
      if (!response.ok) {
        let code; let fields = []
        try {
          const problem = await response.json()
          code = typeof problem.code === 'string' ? problem.code : undefined
          fields = problemFields.filter(field => Object.hasOwn(problem.errors ?? {}, field))
        } catch { /* Ignore untrusted error text and submitted values. */ }
        const retry = response.headers.get('Retry-After')
        throw new AuthError(response.status, code, /^\d+$/.test(retry ?? '') ? Math.min(Number(retry), 3600) : null, fields)
      }
      const data = response.status === 204 ? null : await response.json()
      combined.throwIfAborted()
      return withRevision ? { data, etag: response.headers.get('ETag') } : data
    } catch (error) {
      if (signal?.aborted) throw abort()
      if (error instanceof AuthError) throw error
      if (timeout.aborted) throw new AuthError(0, 'TIMEOUT')
      throw new AuthError(response?.ok ? 503 : 0, response?.ok ? 'INVALID_RESPONSE' : 'NETWORK')
    }
  }
  async function bootstrap(signal) {
    const body = await request('/auth/csrf', { signal })
    if (typeof body?.requestToken !== 'string' || !body.requestToken) throw new AuthError(503, 'INVALID_RESPONSE')
    return body.requestToken
  }
  return {
    resetCsrf() { ++binding },
    me: async signal => currentSession(await request('/me', { signal })),
    async login(email, password, signal) {
      const expected = ++binding
      const csrfToken = await bootstrap(signal); ensureBinding(expected, signal)
      const current = currentSession(await request('/auth/login', { method: 'POST', body: { email, password }, signal, csrfToken }))
      ensureBinding(expected, signal); ++binding
      return current
    },
    async logout(signal) {
      const expected = ++binding
      const csrfToken = await bootstrap(signal); ensureBinding(expected, signal)
      await request('/auth/logout', { method: 'POST', signal, csrfToken })
      ensureBinding(expected, signal); ++binding
    },
    async authenticated(path, options = {}) {
      const expected = binding
      const unsafe = options.method && !['GET', 'HEAD'].includes(options.method)
      const csrfToken = unsafe ? await bootstrap(options.signal) : undefined
      ensureBinding(expected, options.signal)
      try {
        const result = await request(path, { ...options, csrfToken, withRevision: true })
        ensureBinding(expected, options.signal)
        return result
      } catch (error) {
        ensureBinding(expected, options.signal)
        // Refresh only the security context; the rejected business command is never replayed.
        if (error.code === 'AUTH_CSRF_INVALID') {
          try { await bootstrap(options.signal) } catch { ensureBinding(expected, options.signal) }
          ensureBinding(expected, options.signal)
        }
        throw error
      }
    },
  }
}
