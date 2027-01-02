import { expect, test } from '@playwright/test'

// Supplier-only and Procurement-Officer-only sessions use the architectural screens (supplier-workspace.spec.js and
// procurement-workspace.spec.js). The shared Supplier Catalog screens tested here still serve sessions that hold
// another business role, so these tests run as such sessions.
const sharedRoles = { SUPPLIER: ['SUPPLIER', 'SITE_ENGINEER'], PROCUREMENT_OFFICER: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] }

const id = tail => '0199f2cf-5a5a-7abc-8def-0123456789a' + tail
const root = '/api/v1/suppliers', owner = root + '/me', listings = owner + '/materials'
const tag = (letter, module = 'sc-v1') => '"' + module + '.' + letter.repeat(42) + 'A"'
const supplier = { supplierId: id(1), companyName: 'North Supplier' }
const material = { materialId: id(2), materialCategoryId: id(3), materialCategoryName: 'Aggregates', name: 'Limestone', defaultUnit: 'kg', specification: null }

async function fixture(page, initialRole) {
  let role = initialRole, profile = null, listing = null, revision = tag('A'), stale = false, hold = null
  const calls = []
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request()
    const url = new URL(request.url()), path = url.pathname
    if (!path.startsWith('/api/')) {
      const response = await fetch('http://127.0.0.1:5181' + path + url.search)
      return route.fulfill({ status: response.status, contentType: response.headers.get('Content-Type'), body: Buffer.from(await response.arrayBuffer()) })
    }
    const call = { path, method: request.method(), headers: request.headers(), query: Object.fromEntries(url.searchParams), body: request.postDataJSON() }
    calls.push(call)
    const reply = (data, status = 200, etag) => route.fulfill({ status, contentType: 'application/json',
      headers: { 'Cache-Control': 'no-store', ...(etag && { ETag: etag }) }, body: JSON.stringify(data) })
    const fail = (status, code) => reply({ code, detail: 'private diagnostic' }, status)
    const list = (data, total = data.length, pages = total ? 1 : 0) => reply({ data, page: {
      number: Number(call.query.page) || 1, size: Number(call.query.pageSize) || 25, totalItems: total, totalPages: pages,
    } })
    const session = () => ({ user: { id: role + '-user', organizationId: role + '-org', fullName: 'Fixture Account', roles: sharedRoles[role] ?? [role] },
      session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } })
    if (path === '/api/v1/me') return role ? reply(session()) : fail(401, 'AUTH_REQUIRED')
    if (path === '/api/v1/auth/csrf') return reply({ requestToken: 'fixture-csrf' })
    if (path === '/api/v1/auth/logout') { role = null; return route.fulfill({ status: 204 }) }
    if (path === '/api/v1/auth/login') { role = 'MANAGER'; return reply(session()) }
    if (path === '/api/v1/materials') return list([material])
    if (path === '/api/v1/materials/' + id(2)) return reply(material, 200, tag('A', 'm-v1'))
    if (path === owner) {
      if (call.method === 'GET') return profile ? reply(profile, 200, revision) : fail(404, 'RESOURCE_NOT_FOUND')
      if (stale) {
        stale = false
        profile.companyName = 'Updated elsewhere'
        revision = tag('C')
        return fail(412, 'SUPPLIER_VERSION_CONFLICT')
      }
      profile = { ...supplier, status: 'ACTIVE', companyName: call.body.companyName }
      return reply(profile, call.method === 'POST' ? 201 : 200, revision)
    }
    if (path === owner + '/activate' || path === owner + '/deactivate') {
      profile.status = path.endsWith('/deactivate') ? 'INACTIVE' : 'ACTIVE'
      revision = tag('D')
      return reply(profile, 200, revision)
    }
    if (path === listings && call.method === 'GET') return list(listing ? [listing] : [])
    if (path === listings && call.method === 'POST') {
      listing = { supplierMaterialId: id(4), materialId: id(2), availabilityStatus: null, supplierProductCode: null, productDescription: null, ...call.body }
      return reply(listing, 201, tag('B'))
    }
    if (path === listings + '/' + id(4)) {
      if (call.method === 'GET') return reply(listing, 200, tag('B'))
      listing = { ...listing, ...call.body }
      return reply(listing, 200, tag('E'))
    }
    if (path === root) {
      if (role !== 'PROCUREMENT_OFFICER') return fail(403, 'ACCESS_DENIED')
      if (hold && call.query.search === 'delayed') {
        hold.started()
        await hold.wait
        return list([{ ...supplier, companyName: 'Late directory result' }])
      }
      return list(call.query.page === '2' ? [{ supplierId: id(5), companyName: 'Second Supplier' }] : [supplier], 26, 2)
    }
    if (path === root + '/' + id(1)) return reply(supplier)
    if (path === root + '/' + id(1) + '/materials') return list([{ ...material, availabilityStatus: null, supplierProductCode: 'PRIVATE-MARKER' }])
    return fail(404, 'RESOURCE_NOT_FOUND')
  })
  return { calls, nextStale: () => { stale = true }, delay() {
    let finish, started
    hold = { wait: new Promise(done => { finish = done }), started: () => started() }
    return { started: new Promise(done => { started = done }), finish }
  } }
}

test('owner validates, preserves a conflicting draft, and manages retained listings on a narrow viewport', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  const mock = await fixture(page, 'SUPPLIER')
  await page.goto('/supplier-catalog/manage')
  const name = page.getByLabel('Supplier display name')
  await page.getByRole('button', { name: 'Create profile' }).click()
  await expect(page.getByRole('alert')).toHaveText('This field is required.')
  await name.fill('North Supplier')
  await page.getByRole('button', { name: 'Create profile' }).click()
  await expect(page.getByText('Supplier profile created.')).toBeVisible()
  mock.nextStale()
  await name.fill('My unsaved display name')
  const save = page.getByRole('button', { name: 'Save display name' })
  await save.click()
  await expect(page.getByRole('alert')).toContainText('This record changed')
  await expect(name).toHaveValue('My unsaved display name')
  expect(mock.calls.filter(call => call.path === owner && call.method === 'PATCH')).toHaveLength(1)
  await save.click()
  await expect(page.getByText('Display name saved.')).toBeVisible()
  expect(mock.calls.filter(call => call.path === owner && call.method === 'PATCH').map(call => call.headers['if-match'])).toEqual([tag('A'), tag('C')])

  await page.getByRole('button', { name: 'Add listing' }).click()
  const editor = page.getByRole('region', { name: 'Add listing' })
  const pick = editor.getByRole('button', { name: 'Choose material' })
  await pick.click()
  await page.keyboard.press('Escape')
  await expect(pick).toBeFocused()
  await pick.click()
  await page.getByRole('button', { name: 'Limestone', exact: true }).click()
  await editor.getByLabel('Supplier SKU').fill('FIXTURE-SKU')
  await editor.getByLabel('Listing availability').selectOption('AVAILABLE')
  await editor.getByRole('button', { name: 'Save listing' }).click()
  await expect(page.getByText('SKU FIXTURE-SKU')).toBeVisible()
  await page.getByRole('button', { name: 'Edit listing: Limestone' }).click()
  await page.getByLabel('Listing availability').selectOption('')
  await page.getByRole('button', { name: 'Save listing' }).click()
  await expect(page.locator('.supplier-results').getByText('Unspecified', { exact: true })).toBeVisible()
  const patch = mock.calls.find(call => call.path === listings + '/' + id(4) && call.method === 'PATCH')
  expect(patch.body).toEqual({ availabilityStatus: null })
  expect(patch.headers['if-match']).toBe(tag('B'))
  expect(patch.headers['x-csrf-token']).toBe('fixture-csrf')
  await page.getByRole('button', { name: 'Deactivate profile' }).click()
  await expect(page.getByText('Profile deactivated.')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Limestone' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Add listing' })).toHaveCount(0)
  expect(mock.calls.find(call => call.path.endsWith('/deactivate')).body).toEqual({ expectedSupplierRevision: tag('C').slice(1, -1) })
  await page.getByRole('button', { name: 'Activate profile' }).click()
  await expect(page.getByRole('button', { name: 'Add listing' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390)
})

test('buyer paginates, sees the public projection and discards a late response after account switch', async ({ page }) => {
  const mock = await fixture(page, 'PROCUREMENT_OFFICER')
  await page.goto('/supplier-catalog')
  await expect(page.getByRole('link', { name: 'North Supplier' })).toBeVisible()
  await page.getByRole('button', { name: 'Next' }).click()
  await expect(page.getByRole('link', { name: 'Second Supplier' })).toBeVisible()
  await page.getByRole('button', { name: 'Previous' }).click()
  await page.getByRole('link', { name: 'North Supplier' }).click()
  await expect(page.getByRole('heading', { name: 'Limestone' })).toBeVisible()
  await expect(page.getByText('PRIVATE-MARKER')).toHaveCount(0)
  await page.getByLabel('Availability', { exact: true }).selectOption('UNSPECIFIED')
  await page.getByRole('button', { name: 'Apply filters' }).click()
  await expect.poll(() => mock.calls.some(call => call.path.endsWith(id(1) + '/materials') && call.query.availabilityStatus === 'UNSPECIFIED')).toBe(true)
  await page.getByRole('link', { name: 'Back to suppliers' }).click()
  const delayed = mock.delay()
  await page.getByLabel('Search supplier names').fill('delayed')
  await page.getByRole('button', { name: 'Apply filters' }).click()
  await delayed.started
  try {
    await page.getByRole('button', { name: 'Sign out' }).click()
    await page.getByLabel('Email').fill('manager@example.test')
    await page.getByLabel('Password', { exact: true }).fill('fixture password')
    await page.getByRole('button', { name: 'Sign in' }).click()
    await expect(page.getByRole('heading', { level: 1, name: /Welcome|Fixture Account/ })).toBeVisible()
  } finally { delayed.finish() }
  await expect(page.getByText('Late directory result')).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Find Suppliers' })).toHaveCount(0)
  await page.goto('/supplier-catalog')
  await expect(page.getByRole('heading', { name: 'Supplier Catalog unavailable' })).toBeVisible()
})
