import assert from 'node:assert/strict'
import test from 'node:test'
import { AuthError } from './authApi.js'
import { AuthSession, logoutIntent } from './authSession.js'

const current = { user: { id: 'fixture-user', fullName: 'Fixture User', organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'] }, session: { idleExpiresAtUtc: '2026-10-25T20:30:00Z', absoluteExpiresAtUtc: '2026-10-26T04:00:00Z' } }
const intent = () => { let pending = false; return { pending: () => pending, set: value => { pending = value } } }

test('restore gates content and preserves session intent on 503 but invalidates on 401', async () => {
  const api = { me: async () => current }
  const model = new AuthSession(api, intent())
  await model.restore(); assert.equal(model.state.status, 'authenticated')
  api.me = async () => { throw new AuthError(503) }
  await model.restore(); assert.equal(model.state.status, 'unavailable'); assert.equal(model.state.current, null)
  api.me = async () => current
  await model.restore(); assert.equal(model.state.status, 'authenticated')
  api.me = async () => { throw new AuthError(401) }
  await model.restore(); assert.equal(model.state.status, 'anonymous'); assert.equal(model.state.current, null); assert.equal(model.state.error.status, 401)
})

test('late restoration cannot reopen private content after explicit sign-out', async () => {
  let resolve
  const api = { me: () => new Promise(done => { resolve = done }), logout: async () => {} }
  const model = new AuthSession(api, intent())
  const restoring = model.restore(); await model.logout(); resolve(current); await restoring
  assert.equal(model.state.current, null); assert.equal(model.state.status, 'anonymous')
})

test('failed logout hides private state and persists only a non-secret intent across reloads', async () => {
  const entries = new Map()
  const storage = { getItem: key => entries.get(key), setItem: (key, value) => entries.set(key, value), removeItem: key => entries.delete(key) }
  const marker = logoutIntent(storage)
  let reads = 0
  const api = { me: async () => { reads++; return current }, logout: async () => { throw new AuthError() } }
  const model = new AuthSession(api, marker); await model.restore(); await model.logout()
  assert.equal(model.state.current, null); assert.equal(model.state.logoutPending, true)
  assert.deepEqual([...entries], [['buildpro.logoutPending', '1']])
  const reopened = new AuthSession(api, logoutIntent(storage)); await reopened.restore()
  assert.equal(reads, 1); assert.equal(reopened.state.status, 'anonymous')
  api.logout = async () => {}; await reopened.logout(); assert.equal(entries.size, 0)
})

test('pending login is single-flight and failures retain no private identity', async () => {
  let resolve; let calls = 0
  const model = new AuthSession({ login: () => { calls++; return new Promise(done => { resolve = done }) } }, intent())
  const first = model.login('fixture@example.test', 'fixture-only'); assert.equal(await model.login('fixture@example.test', 'fixture-only'), false)
  resolve(current); assert.equal(await first, true); assert.equal(calls, 1)
  assert.equal(model.state.current, current)
})

test('storage-disabled sign-out still fails closed in memory', () => {
  const marker = logoutIntent({ getItem() { throw Error() }, setItem() { throw Error() }, removeItem() { throw Error() } })
  const model = new AuthSession({}, marker); model.hideForLogout(); assert.equal(marker.pending(), true); assert.equal(model.state.current, null)
})

test('cancelled login and rate limits cannot restore stale state or submit duplicate requests', async () => {
  let resolve
  const api = { login: () => new Promise(done => { resolve = done }), logout: async () => {} }
  const model = new AuthSession(api, intent()); const pending = model.login('fixture@example.test', 'fixture-only')
  model.hideForLogout(); resolve(current); assert.equal(await pending, false); assert.equal(model.state.current, null)
  api.login = async () => { throw new AuthError(429, 'AUTH_RATE_LIMITED', 30) }
  await model.login('fixture@example.test', 'fixture-only')
  assert.ok(model.state.retryAt > Date.now()); assert.equal(await model.login('fixture@example.test', 'fixture-only'), false)
})


test('external logout events never republish the marker or abort a confirmed logout', () => {
  let writes = 0
  const entries = new Map()
  const storage = { getItem: key => entries.get(key), setItem: (key, value) => { writes++; entries.set(key, value) }, removeItem: key => { writes++; entries.delete(key) } }
  const source = logoutIntent(storage)
  const other = new AuthSession({}, logoutIntent(storage))
  source.set(true); assert.equal(writes, 1)
  other.hideForLogout(false); assert.equal(writes, 1)
  source.set(false); other.confirmExternalLogout()
  assert.equal(writes, 2); assert.equal(entries.size, 0)
  assert.equal(other.state.current, null); assert.equal(other.state.logoutPending, false)
})


test('first-visit 401 opens anonymous login without an expired-session error', async () => {
  const model = new AuthSession({ me: async () => { throw new AuthError(401, 'AUTH_REQUIRED') } }, intent())
  await model.restore()
  assert.equal(model.state.status, 'anonymous'); assert.equal(model.state.error, null)
  assert.equal(model.state.current, null); assert.equal(model.state.logoutPending, false)
})

test('initial outage followed by 401 is still an anonymous visit', async () => {
  const api = { me: async () => { throw new AuthError(503) } }
  const model = new AuthSession(api, intent()); await model.restore()
  assert.equal(model.state.status, 'unavailable'); assert.equal(model.state.error.status, 503)
  api.me = async () => { throw new AuthError(401) }; await model.restore()
  assert.equal(model.state.status, 'anonymous'); assert.equal(model.state.error, null)
})

test('confirmed login remains distinguishable through overlapping validation and an outage', async () => {
  const api = { login: async () => current, me: async () => { throw new AuthError(503) } }
  const model = new AuthSession(api, intent()); await model.login('fixture@example.test', 'fixture-only')
  await model.restore(); assert.equal(model.state.status, 'unavailable')
  let finishStale
  api.me = () => new Promise(done => { finishStale = done })
  const stale = model.restore()
  api.me = async () => { throw new AuthError(401) }; await model.restore()
  assert.equal(model.state.status, 'anonymous'); assert.equal(model.state.error.status, 401)
  finishStale(current); await stale
  assert.equal(model.state.current, null); assert.equal(model.state.error.status, 401)
})

test('explicit logout clears prior-session messaging without suppressing invalid credentials', async () => {
  const api = { me: async () => current, logout: async () => {}, login: async () => { throw new AuthError(401, 'AUTH_INVALID_CREDENTIALS') } }
  const model = new AuthSession(api, intent()); await model.restore(); await model.logout()
  api.me = async () => { throw new AuthError(401) }; await model.restore()
  assert.equal(model.state.error, null)
  await model.login('fixture@example.test', 'fixture-only')
  assert.equal(model.state.error.code, 'AUTH_INVALID_CREDENTIALS')
})

test('an old Project response or 401 cannot expose data or invalidate a newer signed-in identity', async () => {
  for (const denied of [false, true]) {
    let finish; let checks = 0
    const api = { me: async () => { checks++; return current }, login: async () => ({ ...current, user: { ...current.user, id: 'new-fixture-user' } }),
      authenticated: () => new Promise((resolve, reject) => { finish = () => denied ? reject(new AuthError(401)) : resolve({ data: 'stale private fixture' }) }) }
    const model = new AuthSession(api, intent()); await model.restore()
    const pending = model.request('/projects'); model.hideForLogout(); await model.login('new@example.test', 'synthetic-only')
    finish(); await assert.rejects(pending, error => error.name === 'AbortError')
    assert.equal(model.state.current.user.id, 'new-fixture-user'); assert.equal(checks, 1)
  }
})

test('current resource 401 revalidates through the auth owner while 403/404/503 preserve identity', async () => {
  for (const status of [401, 403, 404, 503]) {
    let checks = 0
    const api = { me: async () => { if (++checks > 1 && status === 401) throw new AuthError(401); return current }, authenticated: async () => { throw new AuthError(status) } }
    const model = new AuthSession(api, intent()); await model.restore()
    await assert.rejects(model.request('/projects'), error => error.status === status)
    assert.equal(model.state.status, status === 401 ? 'anonymous' : 'authenticated')
    assert.equal(checks, status === 401 ? 2 : 1)
  }
})

test('background validation retains current edits/generation unless identity or capabilities change', async () => {
  const api = { me: async () => current }; const model = new AuthSession(api, intent()); await model.restore()
  const generation = model.state.generation
  await model.restore({ background: true }); assert.equal(model.state.generation, generation)
  api.me = async () => { throw new AuthError(503) }; await model.restore({ background: true })
  assert.equal(model.state.current, current); assert.equal(model.state.status, 'authenticated')
  api.me = async () => ({ ...current, user: { ...current.user, roles: ['SITE_ENGINEER'] } }); await model.restore({ background: true })
  assert.ok(model.state.generation > generation); assert.deepEqual(model.state.current.user.roles, ['SITE_ENGINEER'])
})
