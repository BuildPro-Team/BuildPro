import assert from 'node:assert/strict'
import test from 'node:test'
import { createAuthApi, AuthError } from '../authentication/authApi.js'
import { createProjectApi, ProjectError } from './projectApi.js'
import { canManageProjects, canReadProjects, projectNameError, searchError, strongEtag, trimProjectText } from './projectValidation.js'

// Synthetic adapter fixtures only; never load live credentials into test diagnostics.
const projectId = '019a2f32-1234-7000-8000-000000000001'
const organizationId = '019a2f32-1234-7000-8000-000000000002'
const userId = '019a2f32-1234-7000-8000-000000000003'
const etag = '"p-v1.' + 'A'.repeat(43) + '"'; const memberTag = '"pm-v1.' + 'B'.repeat(43) + '"'
const project = () => ({ projectId, organizationId, name: 'Synthetic Project', status: 'ACTIVE', createdAt: '2026-10-28T00:00:00Z' })
const member = () => ({ projectId, userId, fullName: 'Synthetic member', buyerRoles: ['SITE_ENGINEER'], joinedAt: '2026-10-28T00:00:00Z', etag: memberTag })
const page = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const json = (value, headers = {}, status = 200) => new Response(JSON.stringify(value), { status, headers })

test('all nine adapters use the single HTTPS cookie/CSRF transport with exact DTOs, query encoding and revisions', async () => {
  const calls = []; let csrf = 0
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async (url, options) => {
    calls.push({ url, options }); const path = new URL(url).pathname
    if (path.endsWith('/csrf')) return json({ requestToken: 'synthetic-binding-' + ++csrf })
    if (options.method === 'DELETE') return new Response(null, { status: 204 })
    if (path.endsWith('/eligible-members')) return json(page([{ userId, fullName: 'Synthetic member', buyerRoles: ['SITE_ENGINEER'] }]))
    if (path.endsWith('/members')) return options.method === 'GET' ? json(page([member()])) : json(member(), { ETag: memberTag })
    if (path === '/api/v1/projects' && options.method === 'GET') return json(page([project()]))
    return json(project(), { ETag: etag })
  } })
  const api = createProjectApi(owner.authenticated)
  await api.list({ search: 'A%_\\ &é', status: 'ACTIVE', page: 2, pageSize: 10, direction: 'desc' })
  assert.equal((await api.detail(projectId)).etag, etag)
  await api.create('Synthetic Project'); await api.rename(projectId, 'Changed', etag); await api.complete(projectId, etag)
  assert.equal((await api.members(projectId)).data[0].etag, memberTag)
  await api.eligible(projectId); await api.add(projectId, userId); await api.remove(projectId, member())
  const business = calls.filter(call => !call.url.endsWith('/csrf')); assert.equal(business.length, 9); assert.equal(csrf, 5)
  assert.equal(new URL(business[0].url).searchParams.get('search'), 'A%_\\ &é')
  assert.equal(new URL(business[0].url).searchParams.get('page'), '2')
  assert.deepEqual(JSON.parse(business[2].options.body), { name: 'Synthetic Project' })
  assert.deepEqual(JSON.parse(business[3].options.body), { name: 'Changed' }); assert.equal(business[3].options.headers['If-Match'], etag)
  assert.deepEqual(JSON.parse(business[4].options.body), { expectedProjectRevision: etag.slice(1, -1) })
  assert.deepEqual(JSON.parse(business[7].options.body), { userId })
  assert.equal(business[8].options.body, undefined); assert.equal(business[8].options.headers['If-Match'], memberTag)
  for (const call of calls) {
    assert.equal(new URL(call.url).origin, 'https://buildpro.test')
    assert.equal(call.options.credentials, 'same-origin'); assert.equal(call.options.redirect, 'error'); assert.equal(call.options.cache, 'no-store')
    assert.equal(call.options.headers.Authorization, undefined); assert.equal(call.options.headers.Cookie, undefined)
  }
  for (const call of business.filter(call => call.options.method !== 'GET')) assert.ok(call.options.headers['X-CSRF-TOKEN'])
})

test('HTTP is rejected before any Project or CSRF request', async () => {
  let calls = 0
  const owner = createAuthApi({ origin: 'http://localhost:5173', fetchImpl: async () => { calls++ } })
  await assert.rejects(createProjectApi(owner.authenticated).create('Name'), error => error.code === 'HTTPS_REQUIRED')
  assert.equal(calls, 0)
})

for (const status of [400, 401, 403, 404, 409, 412, 422, 428, 503]) test(`Project ${status} is safe and never automatically replayed`, async () => {
  let writes = 0
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async url => {
    if (url.endsWith('/csrf')) return json({ requestToken: 'synthetic-csrf' })
    writes++; return json({ code: 'PROJECT_VALIDATION_FAILED', errors: { name: ['untrusted marker'], privateField: ['unsafe'] }, detail: 'unsafe marker' }, {}, status)
  } })
  await assert.rejects(createProjectApi(owner.authenticated).create('Name'), error => error instanceof ProjectError && error.status === status && !error.message.includes('marker') && error.fields.join() === 'name')
  assert.equal(writes, 1)
})

test('CSRF rejection refreshes only the security context, leaving the business write for an explicit new action', async () => {
  let bootstraps = 0; let writes = 0
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async url => {
    if (url.endsWith('/csrf')) { bootstraps++; return json({ requestToken: 'synthetic-csrf' }) }
    writes++; return json({ code: 'AUTH_CSRF_INVALID' }, {}, 400)
  } })
  await assert.rejects(createProjectApi(owner.authenticated).create('Name'), error => error.code === 'AUTH_CSRF_INVALID')
  assert.equal(writes, 1); assert.equal(bootstraps, 2)
})

test('obsolete CSRF bootstrap cannot dispatch a write into another session binding', async () => {
  let resolve; let writes = 0
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async url => {
    if (url.endsWith('/csrf')) return new Promise(done => { resolve = done })
    writes++; return json(project(), { ETag: etag })
  } })
  const pending = createProjectApi(owner.authenticated).create('Name'); owner.resetCsrf(); resolve(json({ requestToken: 'synthetic-old-binding' }))
  await assert.rejects(pending, error => error.name === 'AbortError'); assert.equal(writes, 0)
})

test('timeout and caller cancellation remain bounded without retry', async () => {
  let calls = 0
  const wait = async (_url, options) => { calls++; return new Promise((_, reject) => { options.signal.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')), { once: true }) }) }
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: wait, timeoutMs: 10 })
  const keepAlive = setTimeout(() => {}, 1000)
  try { await assert.rejects(createProjectApi(owner.authenticated).detail(projectId), error => error.code === 'TIMEOUT') }
  finally { clearTimeout(keepAlive) }
  const controller = new AbortController(); const pending = createProjectApi(owner.authenticated).detail(projectId, controller.signal); controller.abort()
  await assert.rejects(pending, error => error.name === 'AbortError'); assert.equal(calls, 2)
})

test('invalid/wrong-resource representations and missing or wrong-kind revisions fail closed', async () => {
  const bad = createProjectApi(async () => ({ data: { ...project(), projectId: userId }, etag }))
  await assert.rejects(bad.detail(projectId), error => error.code === 'INVALID_RESPONSE')
  await assert.rejects(bad.rename(projectId, 'Name', memberTag), error => error.status === 428)
  await assert.rejects(bad.complete(projectId, 'W/' + etag), error => error.status === 428)
  await assert.rejects(bad.remove(projectId, { ...member(), projectId: userId }), error => error.status === 428)
  const missing = createProjectApi(async () => ({ data: project(), etag: null }))
  await assert.rejects(missing.detail(projectId), error => error.code === 'INVALID_RESPONSE')
  const mismatch = createProjectApi(async () => ({ data: member(), etag }))
  await assert.rejects(mismatch.add(projectId, userId), error => error.code === 'INVALID_RESPONSE')
  const brokenPage = createProjectApi(async () => ({ data: { data: [project()], page: { number: 1, size: 1000, totalItems: 1, totalPages: 1 } } }))
  await assert.rejects(brokenPage.list(), error => error.code === 'INVALID_RESPONSE')
})

test('name/search rules match scalar, trim, composition and control policies', () => {
  assert.equal(projectNameError('😀'.repeat(200)), null); assert.ok(projectNameError('😀'.repeat(201)))
  for (const invalid of ['', '\u3000\t', 'A\0B', 'A\u001fB', 'A\u009fB', String.fromCharCode(0xd800), String.fromCharCode(0xdfff)]) assert.ok(projectNameError(invalid))
  assert.equal(trimProjectText('\u3000e\u0301\t'), 'e\u0301'); assert.equal(trimProjectText('\ufeffA\ufeff'), '\ufeffA\ufeff')
  assert.equal(searchError('😀'.repeat(200)), null); assert.ok(searchError('😀'.repeat(201))); assert.ok(searchError('A\0B'))
  assert.equal(strongEtag(etag, 'p-v1'), true); assert.equal(strongEtag(memberTag, 'p-v1'), false)
})

test('role hints combine eligible roles without granting supplier/admin-only Project access', () => {
  for (const roles of [['SUPPLIER'], ['SYSTEM_ADMINISTRATOR']]) assert.equal(canReadProjects({ organizationId, roles }), false)
  assert.equal(canReadProjects({ organizationId, roles: ['SUPPLIER', 'SITE_ENGINEER'] }), true)
  assert.equal(canManageProjects({ organizationId, roles: ['SYSTEM_ADMINISTRATOR', 'MANAGER'] }), true)
  assert.equal(canManageProjects({ organizationId, roles: ['PROCUREMENT_OFFICER'] }), false)
  assert.equal(canReadProjects({ organizationId: null, roles: ['MANAGER'] }), false)
})

test('network failures and malformed JSON are sanitized', async () => {
  for (const fetchImpl of [async () => { throw new Error('unsafe diagnostics') }, async () => new Response('{')]) {
    const api = createProjectApi(createAuthApi({ origin: 'https://buildpro.test', fetchImpl }).authenticated)
    await assert.rejects(api.detail(projectId), error => !error.message.includes('unsafe') && [0, 503].includes(error.status))
  }
  assert.equal(new AuthError(503).fields.length, 0)
})
