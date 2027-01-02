import assert from 'node:assert/strict'
import test from 'node:test'
import { createAuthApi, validateCredentials } from './authApi.js'

export const session = () => ({ user: { id: 'fixture-user', fullName: 'Fixture User', organizationId: 'fixture-org', roles: ['MANAGER', 'SITE_ENGINEER'] }, session: { absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString(), idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString() } })
const json = (body, status = 200, headers = {}) => new Response(JSON.stringify(body), { status, headers })

test('Web uses only same-origin cookie transport with fresh identity-bound CSRF and unmodified passwords', async () => {
  const calls = []
  let binding = 0
  const api = createAuthApi({ origin: 'https://buildpro.example', fetchImpl: async (url, options) => {
    calls.push({ url, options })
    if (url.endsWith('/csrf')) return json({ requestToken: `request-${++binding}` })
    if (url.endsWith('/logout')) return new Response(null, { status: 204 })
    return json({ ...session(), ignored: 'not part of the client contract' })
  } })
  const current = await api.login(' USER@example.test ', ' password with spaces ')
  await api.me(); await api.logout()
  assert.deepEqual(Object.keys(current), ['user', 'session'])
  assert.deepEqual(calls.map(x => new URL(x.url).pathname), ['/api/v1/auth/csrf', '/api/v1/auth/login', '/api/v1/me', '/api/v1/auth/csrf', '/api/v1/auth/logout'])
  assert.equal(JSON.parse(calls[1].options.body).password, ' password with spaces ')
  assert.equal(calls[1].options.headers['X-CSRF-TOKEN'], 'request-1')
  assert.equal(calls[4].options.headers['X-CSRF-TOKEN'], 'request-2')
  assert.equal(calls[4].options.body, undefined)
  for (const { options } of calls) {
    assert.equal(options.credentials, 'same-origin'); assert.equal(options.redirect, 'error'); assert.equal(options.cache, 'no-store')
    assert.equal(options.headers.Authorization, undefined); assert.equal(options.headers.Cookie, undefined)
  }
})

test('HTTP is rejected before any credential request', async () => {
  let called = false
  const api = createAuthApi({ origin: 'http://localhost:5173', fetchImpl: () => { called = true } })
  await assert.rejects(api.login('fixture@example.test', 'fixture-only'), error => error.code === 'HTTPS_REQUIRED')
  assert.equal(called, false)
})

test('image uploads and removal preserve the raw body, CSRF and conditional revision', async () => {
  const path = '/images/avatars/11111111-2222-3333-4444-555555555555'
  const file = new Blob([new Uint8Array([137, 80, 78, 71])], { type: 'image/png' })
  const writes = []
  let csrf = 0
  const api = createAuthApi({ origin: 'https://buildpro.example', fetchImpl: async (url, options) => {
    if (url.endsWith('/auth/csrf')) return json({ requestToken: `fixture-${++csrf}` })
    assert.equal(url, `https://buildpro.example/api/v1${path}`)
    writes.push(options)
    return json({ hasImage: options.method === 'PUT' })
  } })
  await api.authenticated(path, { method: 'PUT', body: file, ifMatch: '"none"' })
  await api.authenticated(path, { method: 'DELETE', ifMatch: '"previous"' })
  assert.equal(writes[0].body, file)
  assert.equal(writes[0].headers['Content-Type'], 'image/png')
  assert.equal(writes[0].headers['If-Match'], '"none"')
  assert.equal(writes[0].headers['X-CSRF-TOKEN'], 'fixture-1')
  assert.equal(writes[0].credentials, 'same-origin')
  assert.equal(writes[1].body, undefined)
  assert.equal(writes[1].headers['If-Match'], '"previous"')
  assert.equal(writes[1].headers['X-CSRF-TOKEN'], 'fixture-2')
})

test('bounded form validation preserves password whitespace', () => {
  assert.deepEqual(validateCredentials('person@example.test', ' '), {})
  assert.ok(validateCredentials('', '').email)
  assert.ok(validateCredentials('invalid', 'x'.repeat(1025)).password)
})

for (const status of [400, 401, 403, 429, 503]) test(`safe errors for ${status} never echo server payloads or retry login`, async () => {
  let calls = 0
  const api = createAuthApi({ origin: 'https://buildpro.example', fetchImpl: async url => {
    calls++
    return url.endsWith('/csrf') ? json({ requestToken: 'synthetic-csrf' })
      : json({ code: status === 401 ? 'AUTH_INVALID_CREDENTIALS' : 'AUTH_CSRF_INVALID', detail: 'untrusted-server-marker' }, status, { 'Retry-After': '30' })
  } })
  await assert.rejects(api.login('fixture@example.test', 'fixture-only'), error => error.status === status && !error.message.includes('untrusted-server-marker') && error.retryAfter === 30)
  assert.equal(calls, 2)
})

test('network and malformed success responses are sanitized', async () => {
  const api = createAuthApi({ origin: 'https://buildpro.example', fetchImpl: () => { throw new Error('unsafe-marker') } })
  await assert.rejects(api.me(), error => error.status === 0 && !error.message.includes('unsafe-marker'))
  const invalid = createAuthApi({ origin: 'https://buildpro.example', fetchImpl: async () => json({}) })
  await assert.rejects(invalid.me(), error => error.status === 503)
})
