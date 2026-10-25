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
  await model.restore(); assert.equal(model.state.status, 'anonymous'); assert.equal(model.state.current, null)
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
