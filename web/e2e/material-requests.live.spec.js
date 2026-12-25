import { readFile, stat } from 'node:fs/promises'
import { test, expect } from '@playwright/test'

// Real HTTPS Material Requests (Issue #34) against the disposable CI API:
// Chromium -> Vite preview (TLS, disposable CA) -> real ASP.NET Core API (TLS) -> PostgreSQL 18.
// No route mocks, no certificate bypass (ignoreHTTPSErrors stays false), cookie + CSRF only.

const fixturePath = process.env.BUILDPRO_LIVE_FIXTURE_FILE
if (!fixturePath) throw new Error('Missing private live fixture file.')
const fixtureInfo = await stat(fixturePath)
if ((fixtureInfo.mode & 0o077) !== 0) throw new Error('The live fixture file must be owner-only.')
const fixture = JSON.parse(await readFile(fixturePath, 'utf8'))
if (fixture.disposableDatabase !== 'buildpro_test_clients18') throw new Error('Invalid disposable fixture marker.')

const STRONG_MR_ETAG = /^"mr-v1\.[A-Za-z0-9_-]{43}"$/u
const ENGINEER_NAME = 'Catalog Site Engineer Fixture'
const shared = {}

test.describe.configure({ mode: 'serial' })

async function login(page, accountName) {
  const account = fixture.accounts[accountName]
  if (!account?.email?.endsWith('@buildpro.test') || typeof account.password !== 'string' || account.password.length < 32) {
    throw new Error('Invalid synthetic account fixture.')
  }
  await page.goto('/')
  await page.getByLabel('Email address').fill(account.email)
  await page.getByLabel('Password', { exact: true }).fill(account.password)
  const loggedIn = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/login')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  const response = await loggedIn
  expect(response.status()).toBe(200)
  const { user } = await response.json()
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  const session = await api(page, 'GET', '/api/v1/me')
  expect(session.status).toBe(200)
  expect(session.body.user.id === user.id && session.body.user.roles.join(',') === user.roles.join(',')).toBe(true)
}

async function logout(page) {
  const confirmed = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/logout')
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  expect((await confirmed).status()).toBe(204)
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
}

async function csrf(page) {
  return page.evaluate(async () => {
    const response = await fetch('/api/v1/auth/csrf', { credentials: 'same-origin' })
    if (!response.ok) throw new Error('CSRF bootstrap failed.')
    return (await response.json()).requestToken
  })
}

// Same-origin fetch from the page: the real session cookie is attached by the browser;
// the CSRF value is passed only when a test deliberately supplies it.
async function api(page, method, path, { body, etag, csrfToken } = {}) {
  return page.evaluate(async ({ method, path, body, etag, csrfToken }) => {
    const headers = {}
    if (body !== undefined) headers['Content-Type'] = 'application/json'
    if (etag) headers['If-Match'] = etag
    if (csrfToken) headers['X-CSRF-TOKEN'] = csrfToken
    const response = await fetch(path, { method, credentials: 'same-origin', headers, body: body === undefined ? undefined : JSON.stringify(body) })
    let responseBody = null
    if (response.status !== 204) { try { responseBody = await response.json() } catch { responseBody = null } }
    return { status: response.status, etag: response.headers.get('etag'), body: responseBody }
  }, { method, path, body, etag, csrfToken })
}

/**
 * Records only booleans and the public ETag of Material Request writes the UI issues.
 * Paused while the test sends its own deliberate API probes.
 */
function recordWrites(page) {
  const writes = []
  writes.paused = false
  page.on('request', request => {
    const path = new URL(request.url()).pathname
    if (writes.paused || request.method() === 'GET' || !/^\/api\/v1\/(projects\/[^/]+\/material-requests|material-requests?|material-request-items)/u.test(path)) return
    const headers = request.headers()
    writes.push({ method: request.method(), path, csrf: Boolean(headers['x-csrf-token']), authorization: 'authorization' in headers, ifMatch: headers['if-match'] ?? null })
  })
  return writes
}

test('setup: a Manager creates two real Projects and adds the Site Engineer to one', async ({ page }) => {
  await login(page, 'manager')
  const token = await csrf(page)
  for (const key of ['member', 'other']) {
    const created = await api(page, 'POST', '/api/v1/projects', { body: { name: `MR live ${key} ${Date.now()}` }, csrfToken: token })
    expect(created.status).toBe(201)
    shared[key] = { id: created.body.projectId, name: created.body.name }
  }
  const eligible = await api(page, 'GET', `/api/v1/projects/${shared.member.id}/eligible-members?search=${encodeURIComponent(ENGINEER_NAME)}`)
  expect(eligible.status).toBe(200)
  const engineer = eligible.body.data.find(user => user.fullName === ENGINEER_NAME)
  expect(Boolean(engineer)).toBe(true)
  const added = await api(page, 'POST', `/api/v1/projects/${shared.member.id}/members`, { body: { userId: engineer.userId }, csrfToken: token })
  expect(added.status).toBe(201)
  await logout(page)
})

test('Site Engineer drafts, edits, removes and submits a Material Request over real HTTPS', async ({ page, context }) => {
  test.setTimeout(240_000)
  await login(page, 'siteEngineer')

  // Real cookie transport: __Host- cookie, Secure + HttpOnly over HTTPS, nothing in script-visible storage.
  const cookie = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  expect(cookie ? { secure: cookie.secure, httpOnly: cookie.httpOnly, sameSite: cookie.sameSite, path: cookie.path } : null)
    .toEqual({ secure: true, httpOnly: true, sameSite: 'Lax', path: '/' })
  expect(new URL(page.url()).protocol).toBe('https:')

  const writes = recordWrites(page)
  await page.getByRole('link', { name: 'Projects', exact: true }).click()
  await page.getByRole('link', { name: `Open ${shared.member.name}` }).click()
  await page.getByRole('link', { name: 'Material Requests', exact: false }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material Requests' })).toBeVisible()
  await expect(page.getByText('No Material Requests found')).toBeVisible()

  await page.getByRole('button', { name: 'New Material Request' }).click()
  await page.getByLabel('Required date (optional)').fill('2027-03-15')
  await page.getByRole('button', { name: 'Create draft' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material Request' })).toBeVisible()
  await expect(page.getByText('Draft', { exact: true })).toBeVisible()
  const requestId = new URL(page.url()).pathname.split('/').at(-1)
  shared.requestId = requestId

  // The new draft is listed for its Project and opens from the list.
  await page.getByRole('link', { name: '← Back to Material Requests' }).click()
  await expect(page.getByText('1 Material Request', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: `Request by ${ENGINEER_NAME}` }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material Request' })).toBeVisible()

  // Real Catalog items: seeded "Search Target Aggregate" (kg) and "Catalog Fixture Material 03" (ton).
  const items = page.getByRole('list', { name: 'Requested items' })
  await page.getByRole('button', { name: 'Add item' }).click()
  await page.getByLabel('Search Materials').fill('Search Target')
  await page.getByRole('button', { name: 'Search', exact: true }).click()
  await page.getByRole('button', { name: 'Choose Search Target Aggregate' }).click()
  await page.getByLabel('Quantity in kg').fill('12.500')
  await page.getByLabel('Specification (optional)').fill('  Grade A, washed  ')
  await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
  await expect(items).toContainText('12.500')
  await expect(items).toContainText('Grade A, washed')

  await page.getByRole('button', { name: 'Add item' }).click()
  await page.getByLabel('Search Materials').fill('Fixture Material 03')
  await page.getByRole('button', { name: 'Search', exact: true }).click()
  await page.getByRole('button', { name: 'Choose Catalog Fixture Material 03' }).click()
  await page.getByLabel('Quantity in ton').fill('3')
  await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
  await expect(items).toContainText('Catalog Fixture Material 03')

  await page.getByRole('button', { name: 'Edit Search Target Aggregate' }).click()
  await page.getByLabel('Quantity').fill('13.25')
  await page.getByLabel('Specification (optional)').fill('Grade B')
  await page.getByRole('button', { name: 'Save item' }).click()
  await expect(items).toContainText('13.25')
  await expect(items).toContainText('Grade B')

  await page.getByRole('button', { name: 'Remove Catalog Fixture Material 03' }).click()
  await page.getByRole('dialog', { name: 'Remove item?' }).getByRole('button', { name: 'Remove item' }).click()
  await expect(items).not.toContainText('Catalog Fixture Material 03')

  // Persisted state read back from the real API.
  let detail = await api(page, 'GET', `/api/v1/material-requests/${requestId}`)
  expect(detail.status).toBe(200)
  expect(STRONG_MR_ETAG.test(detail.etag)).toBe(true)
  expect(detail.body.items.map(line => [line.materialName, line.requestedQuantity, line.unit, line.specification]))
    .toEqual([['Search Target Aggregate', '13.25', 'kg', 'Grade B']])
  expect(detail.body.requiredDate).toBe('2027-03-15')

  // Stale revision: another writer changes the request after this page loaded it.
  await page.getByRole('button', { name: 'Edit Search Target Aggregate' }).click()
  await page.getByLabel('Quantity').fill('20')
  const token = await csrf(page)
  writes.paused = true
  const concurrent = await api(page, 'PATCH', `/api/v1/material-requests/${requestId}`, { body: { requiredDate: '2027-04-01' }, etag: detail.etag, csrfToken: token })
  writes.paused = false
  expect(concurrent.status).toBe(200)
  const rejected = page.waitForResponse(response => response.request().method() === 'PATCH' && new URL(response.url()).pathname.startsWith('/api/v1/material-request-items/'))
  await page.getByRole('button', { name: 'Save item' }).click()
  expect((await rejected).status()).toBe(412)
  await expect(page.getByText('This request changed.', { exact: false })).toBeVisible()
  await expect(page.getByLabel('Quantity')).toHaveValue('20')                       // unsaved input kept
  await page.getByRole('button', { name: 'Save item' }).click()                       // retried deliberately with the refreshed tag
  await expect(items).toContainText('20')
  writes.paused = true
  expect((await api(page, 'PATCH', `/api/v1/material-requests/${requestId}`, { body: { requiredDate: null }, etag: detail.etag, csrfToken: token })).body.code)
    .toBe('MATERIAL_REQUEST_VERSION_CONFLICT')
  expect((await api(page, 'PATCH', `/api/v1/material-requests/${requestId}`, { body: { requiredDate: null }, csrfToken: token })).status).toBe(428)

  writes.paused = false
  await page.getByRole('button', { name: 'Submit for approval' }).click()
  await page.getByRole('dialog', { name: 'Submit for approval?' }).getByRole('button', { name: 'Submit request' }).click()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval/ })).toHaveCount(0)
  await page.reload()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
  writes.paused = true
  detail = await api(page, 'GET', `/api/v1/material-requests/${requestId}`)
  expect([detail.body.status, detail.body.requiredDate, detail.body.items[0].requestedQuantity]).toEqual(['PENDING_APPROVAL', '2027-04-01', '20'])
  const frozen = await api(page, 'POST', `/api/v1/material-requests/${requestId}/items`,
    { body: { materialId: detail.body.items[0].materialId, requestedQuantity: '1' }, etag: detail.etag, csrfToken: token })
  expect([frozen.status, frozen.body.code]).toEqual([409, 'MATERIAL_REQUEST_INVALID_TRANSITION'])

  // Every write the UI issued: cookie + CSRF, never a bearer header; strong parent tag after create.
  expect(writes.length).toBeGreaterThanOrEqual(7)
  for (const write of writes) {
    expect(write.csrf).toBe(true)
    expect(write.authorization).toBe(false)
    if (!write.path.endsWith('/material-requests')) expect(STRONG_MR_ETAG.test(write.ifMatch ?? '')).toBe(true)
  }
  expect(await page.evaluate(() => document.cookie.includes('__Host-buildpro-session'))).toBe(false)
  expect(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending'))).toEqual([])
  expect(await page.evaluate(() => Object.keys(sessionStorage))).toEqual([])

  // CSRF is enforced on the real API: a cookie-only write is refused and creates nothing.
  const before = await api(page, 'GET', `/api/v1/projects/${shared.member.id}/material-requests`)
  const forged = await api(page, 'POST', `/api/v1/projects/${shared.member.id}/material-requests`, { body: {} })
  expect([forged.status, forged.body?.code]).toEqual([400, 'AUTH_CSRF_INVALID'])
  const after = await api(page, 'GET', `/api/v1/projects/${shared.member.id}/material-requests`)
  expect(after.body.page.totalItems).toBe(before.body.page.totalItems)
  await logout(page)
})

test('Project scope and roles are enforced by the real API and shown in the UI', async ({ page }) => {
  test.setTimeout(120_000)
  expect(Boolean(shared.requestId)).toBe(true)
  await page.goto('/')
  expect((await api(page, 'GET', `/api/v1/material-requests/${shared.requestId}`)).status).toBe(401)

  // Site Engineer outside the other Project: concealed 404 for reads and writes, and a denied UI state.
  await login(page, 'siteEngineer')
  let token = await csrf(page)
  for (const result of [
    await api(page, 'GET', `/api/v1/projects/${shared.other.id}/material-requests`),
    await api(page, 'POST', `/api/v1/projects/${shared.other.id}/material-requests`, { body: {}, csrfToken: token }),
  ]) expect([result.status, result.body.code]).toEqual([404, 'RESOURCE_NOT_FOUND'])
  await page.goto(`/projects/${shared.other.id}/material-requests`)
  await expect(page.getByText('This Material Request, item or Project is unavailable or outside your access.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  await logout(page)

  // Procurement Officer who is not a member of the Project: concealed.
  await login(page, 'procurementOfficer')
  const hidden = await api(page, 'GET', `/api/v1/material-requests/${shared.requestId}`)
  expect([hidden.status, hidden.body.code]).toEqual([404, 'RESOURCE_NOT_FOUND'])
  await logout(page)

  // Manager reads organization-wide but cannot write (MR-D02): UI read-only, API 403.
  await login(page, 'manager')
  token = await csrf(page)
  await page.goto(`/projects/${shared.member.id}/material-requests`)
  await expect(page.getByText('Your access is read-only.', { exact: false })).toBeVisible()
  const queue = page.getByRole('region', { name: 'Pending approval queue' })
  await expect(queue.getByRole('list', { name: 'Material Requests' })).toContainText('Pending approval')
  await queue.getByRole('link', { name: `Request by ${ENGINEER_NAME}` }).click()
  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('Search Target Aggregate')
  await page.getByRole('link', { name: '← Back to Material Requests' }).click()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  const managerWrite = await api(page, 'POST', `/api/v1/projects/${shared.member.id}/material-requests`, { body: {}, csrfToken: token })
  expect([managerWrite.status, managerWrite.body.code]).toEqual([403, 'ACCESS_DENIED'])
  await logout(page)

  // Supplier organization: denied by policy without reaching the resource.
  await login(page, 'supplier')
  const supplier = await api(page, 'GET', `/api/v1/material-requests/${shared.requestId}`)
  expect([supplier.status, supplier.body.code]).toEqual([403, 'ACCESS_DENIED'])
  await logout(page)
})

test('Manager returns a submitted request, then approves it after the engineer resubmits', async ({ page }) => {
  await login(page, 'manager')
  const detail = `/material-requests/${shared.requestId}`
  const path = '/api/v1' + detail
  await page.goto(detail)
  const decision = page.getByRole('region', { name: 'Manager decision' })
  await decision.getByRole('radio', { name: 'Request modification' }).check()
  await decision.getByLabel('Reason', { exact: true }).fill('  Check revised quantity  ')
  await decision.getByRole('button', { name: 'Submit decision', exact: true }).click()
  await expect(page.getByText('Modification requested', { exact: true }).first()).toBeVisible()
  await expect(page.getByRole('region', { name: 'Decision history' })).toContainText('Check revised quantity')
  await logout(page)

  await login(page, 'siteEngineer')
  await page.goto(detail)
  await expect(page.getByRole('region', { name: 'Decision history' })).toContainText('Check revised quantity')
  await page.getByRole('button', { name: 'Submit for approval', exact: true }).click()
  await page.getByRole('button', { name: 'Submit request', exact: true }).click()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
  await logout(page)

  await login(page, 'manager')
  await page.goto(detail)
  const current = await api(page, 'GET', path)
  const withoutCsrf = await api(page, 'POST', path + '/approve', { body: {}, etag: current.etag })
  expect([withoutCsrf.status, withoutCsrf.body.code]).toEqual([400, 'AUTH_CSRF_INVALID'])
  const writes = recordWrites(page)
  await decision.getByRole('button', { name: 'Submit decision', exact: true }).click()
  await expect(page.getByText('Approved', { exact: true }).first()).toBeVisible()
  const history = page.getByRole('region', { name: 'Decision history' })
  await expect(history).toContainText('Approved')
  await expect(history).toContainText('Check revised quantity')
  expect(writes).toHaveLength(1)
  expect(writes[0]).toMatchObject({ csrf: true, authorization: false, ifMatch: current.etag })
  await logout(page)
})

test('Manager rejects another request and the engineer sees the terminal status and reason', async ({ page }) => {
  await login(page, 'siteEngineer')
  const source = await api(page, 'GET', `/api/v1/material-requests/${shared.requestId}`)
  const token = await csrf(page)
  const created = await api(page, 'POST', `/api/v1/projects/${shared.member.id}/material-requests`, { body: {}, csrfToken: token })
  expect(created.status).toBe(201)
  const detail = `/material-requests/${created.body.materialRequestId}`
  const path = '/api/v1' + detail
  const item = await api(page, 'POST', path + '/items', {
    body: { materialId: source.body.items[0].materialId, requestedQuantity: '3' }, etag: created.etag, csrfToken: token,
  })
  expect(item.status).toBe(201)
  expect((await api(page, 'POST', path + '/submit', { etag: item.etag, csrfToken: token })).status).toBe(200)
  await logout(page)

  await login(page, 'manager')
  await page.goto(detail)
  const decision = page.getByRole('region', { name: 'Manager decision' })
  await decision.getByRole('radio', { name: 'Reject', exact: true }).check()
  await decision.getByLabel('Reason', { exact: true }).fill('Wrong grade')
  await decision.getByRole('button', { name: 'Submit decision', exact: true }).click()
  await expect(page.getByText('Rejected', { exact: true }).first()).toBeVisible()
  await logout(page)

  await login(page, 'siteEngineer')
  await page.goto(detail)
  await expect(page.getByRole('region', { name: 'Decision history' })).toContainText('Wrong grade')
  await expect(page.getByRole('button', { name: 'Submit for approval' })).toHaveCount(0)
  await logout(page)
})
