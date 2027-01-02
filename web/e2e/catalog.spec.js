import { readFile } from 'node:fs/promises'
import { expect, test } from '@playwright/test'

const categoryId = '0199f2cf-5a5a-7abc-8def-0123456789ab'
const secondCategoryId = '0199f2cf-5a5a-7abc-8def-0123456789ac'
const materialId = '0199f2d0-6b6b-7abc-8def-0123456789ab'
const categoryEtag = '"mc-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"'
const materialEtag = '"m-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"'

function category(name = 'Aggregates') {
  return { materialCategoryId: categoryId, name }
}

function material(name = 'Limestone') {
  return { materialId, materialCategoryId: categoryId, materialCategoryName: 'Aggregates', name, defaultUnit: 'kg', specification: 'Washed' }
}

function deferred() {
  let resolve
  const promise = new Promise(done => { resolve = done })
  return { promise, resolve }
}

// Manager-only sessions use the read-only Material Catalog atelier (manager-workspace.spec.js); the shared catalog
// page covered here remains the read-only view for Site Engineers and the management view for Procurement.
// Procurement-Officer-only sessions manage the catalog in the architectural Material Catalog (procurement-workspace.spec.js).
// The shared catalog page tested here still serves Procurement Officers who hold another business role.
const sharedScreenRoles = roles => roles.length === 1 && roles[0] === 'PROCUREMENT_OFFICER' ? ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] : [...roles]

async function catalogFixture(page, { roles = ['SITE_ENGINEER'], materialResponses = [], writeResponses = [], categoryOptions = {} } = {}) {
  const requests = []
  let currentRoles = sharedScreenRoles(roles)
  let authenticated = true
  let materialAttempt = 0
  let materialDetailAttempt = 0
  let writeAttempt = 0
  let categoryOptionsMode = { ...categoryOptions }
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request()
    const url = new URL(request.url())
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch(`http://127.0.0.1:5181${url.pathname}${url.search}`)
      return route.fulfill({ status: response.status, headers: { 'Content-Type': response.headers.get('Content-Type') || 'text/plain' }, body: Buffer.from(await response.arrayBuffer()) })
    }
    requests.push({ path: url.pathname, query: Object.fromEntries(url.searchParams), method: request.method(), headers: request.headers(), body: request.postDataJSON() })
    const json = (body, status = 200, headers = {}) => route.fulfill({ status, contentType: 'application/json', headers: { 'Cache-Control': 'no-store', ...headers }, body: JSON.stringify(body) })
    const problem = (status, code, errors = {}) => route.fulfill({
      status,
      contentType: 'application/problem+json',
      headers: { 'Cache-Control': 'no-store' },
      body: JSON.stringify({ status, title: 'private-problem-title', detail: 'private-database-detail', code, requestId: 'fixture-request', errors }),
    })
    if (url.pathname === '/api/v1/me') {
      return authenticated
        ? json({ user: { id: 'fixture-user', fullName: 'Catalog User', organizationId: 'fixture-org', roles: currentRoles }, session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } })
        : json({ code: 'AUTH_REQUIRED' }, 401)
    }
    if (url.pathname === '/api/v1/auth/csrf') return json({ requestToken: 'catalog-csrf' })
    if (request.method() === 'POST' || request.method() === 'PATCH') {
      const configured = writeResponses[Math.min(writeAttempt, writeResponses.length - 1)]
      writeAttempt += 1
      configured?.onStart?.()
      try {
        if (configured?.waitFor) await configured.waitFor
        if (configured?.delay) await new Promise(resolve => setTimeout(resolve, configured.delay))
        if (configured?.expire) { authenticated = false; await json({ code: 'AUTH_REQUIRED' }, 401); return }
        if (configured?.abort) { await route.abort('failed'); return }
        if (configured?.status) { await problem(configured.status, configured.code ?? 'CATALOG_INVALID_REQUEST', configured.errors); return }
        const body = request.postDataJSON()
        if (url.pathname === '/api/v1/material-categories') { await json({ materialCategoryId: categoryId, name: body.name }, 201, { ETag: categoryEtag }); return }
        if (url.pathname === `/api/v1/material-categories/${categoryId}`) { await json({ materialCategoryId: categoryId, name: body.name ?? 'Aggregates' }, 200, { ETag: '"mc-v1.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"' }); return }
        if (url.pathname === '/api/v1/materials') { await json({ ...material(body.name), ...body, materialId, materialCategoryName: 'Aggregates' }, 201, { ETag: materialEtag }); return }
        if (url.pathname === `/api/v1/materials/${materialId}`) { await json({ ...material(), ...body, materialId, materialCategoryName: 'Aggregates' }, 200, { ETag: '"m-v1.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"' }); return }
      } finally {
        configured?.onComplete?.()
      }
    }
    if (url.pathname === `/api/v1/material-categories/${categoryId}`) return json(category(), 200, { ETag: categoryEtag })
    if (url.pathname === '/api/v1/material-categories') {
      if (url.searchParams.get('pageSize') === '100') {
        const configured = { ...categoryOptionsMode }
        const requestedPage = Number(url.searchParams.get('page'))
        if (configured.waitFor) await configured.waitFor
        if (configured.delay) await new Promise(resolve => setTimeout(resolve, configured.delay))
        if (configured.status || configured.failPage === requestedPage) return json({ code: 'CATALOG_UNAVAILABLE' }, configured.status ?? 503)
        const optionId = requestedPage === 1 ? categoryId : secondCategoryId
        const optionName = configured.pageNames?.[requestedPage - 1] ?? configured.name
        const data = configured.empty ? [] : [{ ...category(optionName), materialCategoryId: optionId }]
        return json({ data, page: { number: requestedPage, size: 100, totalItems: configured.empty ? 0 : configured.totalItems ?? data.length, totalPages: configured.totalPages ?? (data.length ? 1 : 0) } })
      }
      return json({ data: [category()], page: { number: Number(url.searchParams.get('page')), size: Number(url.searchParams.get('pageSize')), totalItems: 1, totalPages: 1 } })
    }
    if (url.pathname === `/api/v1/materials/${materialId}`) {
      const etag = materialDetailAttempt++ === 0 ? materialEtag : '"m-v1.CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC"'
      return json(material(), 200, { ETag: etag })
    }
    if (url.pathname === '/api/v1/materials') {
      const configured = materialResponses[Math.min(materialAttempt, materialResponses.length - 1)]
      materialAttempt += 1
      if (configured?.waitFor) await configured.waitFor
      if (configured?.delay) await new Promise(resolve => setTimeout(resolve, configured.delay))
      if (configured?.expire) { authenticated = false; return json({ code: 'AUTH_REQUIRED' }, 401) }
      if (configured?.status) return json({ code: configured.code ?? 'CATALOG_UNAVAILABLE', detail: 'private-database-detail' }, configured.status)
      if (configured?.malformed) return json({ data: [{ unexpected: true }], page: { number: 1, size: 25, totalItems: 1, totalPages: 1 } })
      const name = configured?.name ?? (url.searchParams.get('search') || 'Limestone')
      const data = configured?.empty ? [] : [material(name)]
      const requestedPage = Number(url.searchParams.get('page'))
      return json({ data, page: { number: requestedPage, size: Number(url.searchParams.get('pageSize')), totalItems: configured?.totalItems ?? data.length, totalPages: configured?.totalPages ?? (data.length ? 1 : 0) } })
    }
    return json({}, 404)
  })
  requests.setRoles = roles => { currentRoles = sharedScreenRoles(roles) }
  requests.setCategoryOptions = next => { categoryOptionsMode = { ...next } }
  return requests
}

async function openCatalog(page) {
  await page.goto('/')
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material catalog' })).toBeVisible()
}

test('the materials table becomes labelled row cards on a narrow page without widening it', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 850 })
  await catalogFixture(page)
  await page.goto('/')
  await page.getByRole('button', { name: 'Toggle navigation' }).click()
  await page.getByRole('button', { name: 'Material Catalog' }).click()

  const table = page.getByRole('region', { name: 'Shared materials table' })
  await expect(table.getByRole('rowheader', { name: 'Limestone' })).toBeVisible()
  const search = page.getByRole('button', { name: 'Search', exact: true })
  await search.focus()
  await page.keyboard.press('Tab')
  await expect(table).toBeFocused()
  // Hybrid table: on phones each row is a card, so no horizontal scrolling is needed at all.
  await expect(table.locator('tbody tr').first()).toHaveCSS('display', 'grid')
  expect(await table.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(0)
  await expect(table.getByRole('button', { name: 'View details' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320)
})

async function revalidateRoles(page, fixture, roles) {
  fixture.setRoles(roles)
  await page.evaluate(() => window.dispatchEvent(new Event('focus')))
  await expect(page.getByRole('heading', { name: 'Welcome, Catalog User' })).toBeVisible()
}

test('authorized users browse, search, filter, sort, paginate and inspect materials', async ({ page }) => {
  const requests = await catalogFixture(page, { materialResponses: [{ totalItems: 26, totalPages: 2 }, { totalItems: 26, totalPages: 2 }, { totalItems: 26, totalPages: 2 }, { totalItems: 26, totalPages: 2 }, { totalItems: 26, totalPages: 2 }] })
  await openCatalog(page)
  await expect(page.getByRole('row', { name: /Limestone Aggregates kg/ })).toBeVisible()
  await page.getByLabel('Search materials').fill('Steel & stone')
  await page.getByRole('button', { name: 'Search' }).click()
  await page.getByRole('combobox', { name: 'Category', exact: true }).selectOption(categoryId)
  await page.getByRole('combobox', { name: 'Sort by', exact: true }).selectOption('categoryName')
  await page.getByRole('combobox', { name: 'Direction', exact: true }).selectOption('desc')
  await page.getByRole('button', { name: 'Next' }).click()
  await page.getByRole('button', { name: 'View details' }).click()
  await expect(page.getByRole('heading', { name: 'Limestone' })).toBeVisible()
  await expect(page.getByText('Washed')).toBeVisible()
  const calls = requests.filter(request => request.path === '/api/v1/materials')
  expect(calls.some(call => call.query.search === 'Steel & stone')).toBe(true)
  expect(calls.some(call => call.query.materialCategoryId === categoryId)).toBe(true)
  expect(calls.some(call => call.query.sort === 'categoryName' && call.query.direction === 'desc')).toBe(true)
  expect(calls.some(call => call.query.page === '2')).toBe(true)
})

test('categories support list, search, details and material filtering', async ({ page }) => {
  const requests = await catalogFixture(page)
  await openCatalog(page)
  await page.getByRole('tab', { name: 'Categories' }).click()
  await expect(page.getByRole('row', { name: /Aggregates/ })).toBeVisible()
  await page.getByLabel('Search categories').fill('Aggregate')
  await page.getByRole('button', { name: 'Search' }).click()
  await page.getByRole('button', { name: 'View details' }).click()
  await expect(page.getByRole('heading', { name: 'Aggregates' })).toBeVisible()
  await page.getByRole('button', { name: 'Close details' }).click()
  await page.getByRole('button', { name: 'View materials' }).click()
  await expect(page.getByRole('tab', { name: 'Materials' })).toHaveAttribute('aria-selected', 'true')
  await expect.poll(() => requests.filter(request => request.path === '/api/v1/materials').at(-1)?.query.materialCategoryId).toBe(categoryId)
})

test('catalog renders loading, empty and retryable unavailable states', async ({ page }) => {
  const categories = deferred(); const materials = deferred()
  await catalogFixture(page, { categoryOptions: { waitFor: categories.promise }, materialResponses: [{ waitFor: materials.promise, status: 503 }, { empty: true }] })
  await page.goto('/')
  try {
    await page.getByRole('button', { name: 'Material Catalog' }).click()
    await expect(page.getByRole('status')).toHaveCount(2)
    await expect(page.getByRole('status').filter({ has: page.getByRole('heading', { name: 'Loading catalog', exact: true }) })).toContainText('Loading catalog')
  } finally { categories.resolve(); materials.resolve() }
  await expect(page.getByRole('heading', { name: 'Catalog temporarily unavailable' })).toBeVisible()
  await page.getByRole('button', { name: 'Try again' }).click()
  await expect(page.getByRole('heading', { name: 'No materials found' })).toBeVisible()
})

test('denied and malformed responses render safe dedicated states', async ({ page }) => {
  await catalogFixture(page, { materialResponses: [{ status: 403, code: 'ACCESS_DENIED' }] })
  await openCatalog(page)
  await expect(page.getByRole('heading', { name: 'Catalog access denied' })).toBeVisible()
  await expect(page.getByText('private-database-detail')).toHaveCount(0)

  await page.unrouteAll({ behavior: 'wait' })
  await catalogFixture(page, { materialResponses: [{ malformed: true }] })
  await page.reload()
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByRole('heading', { name: 'Catalog data could not be displayed' })).toBeVisible()
})

test('System Administrator alone receives no implicit catalog navigation', async ({ page }) => {
  await catalogFixture(page, { roles: ['SYSTEM_ADMINISTRATOR'] })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Welcome, Catalog User' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Material Catalog' })).toHaveCount(0)
})

test('a catalog 401 revalidates the session and removes private catalog content', async ({ page }) => {
  await catalogFixture(page, { materialResponses: [{ expire: true }] })
  await page.goto('/')
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Material catalog' })).toHaveCount(0)
  await expect(page.getByRole('alert')).toContainText('Your session has ended')
})

test('newer catalog requests cannot be overwritten by a stale response', async ({ page }) => {
  await catalogFixture(page, { materialResponses: [{ name: 'Initial' }, { delay: 300, name: 'Slow result' }, { name: 'Fast result' }] })
  await openCatalog(page)
  const search = page.getByLabel('Search materials')
  await search.fill('slow')
  await page.getByRole('button', { name: 'Search' }).click()
  await search.fill('fast')
  await page.getByRole('button', { name: 'Search' }).click()
  await expect(page.getByRole('row', { name: /Fast result/ })).toBeVisible()
  await page.waitForTimeout(350)
  await expect(page.getByText('Slow result')).toHaveCount(0)
})

test('catalog navigation cancels private rendering and remains responsive at 390px', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await catalogFixture(page, { materialResponses: [{ delay: 250, name: 'Late result' }] })
  await page.goto('/')
  await page.getByLabel('Toggle navigation').click()
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await page.getByLabel('Toggle navigation').click()
  await page.getByRole('button', { name: 'Account' }).click()
  await expect(page.getByRole('heading', { name: 'Welcome, Catalog User' })).toBeVisible()
  await page.waitForTimeout(300)
  await expect(page.getByText('Late result')).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('category options load completely before enabling material filtering and editing', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], categoryOptions: { delay: 150, totalItems: 101, totalPages: 2, pageNames: ['Aggregates', 'Metals'] } })
  await openCatalog(page)
  const filter = page.locator('.catalog-toolbar').getByRole('combobox', { name: 'Category', exact: true })
  await expect(filter).toBeDisabled()
  await expect(page.getByText(/Loading category choices/)).toBeVisible()
  await expect(filter).toBeEnabled()
  await expect(filter.getByRole('option', { name: 'Aggregates' })).toHaveCount(1)
  await expect(filter.getByRole('option', { name: 'Metals' })).toHaveCount(1)
  await filter.selectOption(secondCategoryId)
  await expect(filter).toHaveValue(secondCategoryId)
  expect(requests.filter(request => request.path === '/api/v1/material-categories' && request.query.pageSize === '100').map(request => request.query.page)).toEqual(['1', '2'])

  await page.getByRole('button', { name: 'Create material' }).click()
  await expect(page.locator('.catalog-editor').getByRole('combobox', { name: 'Category', exact: true })).toBeEnabled()
  await expect(page.locator('.catalog-editor form button[type="submit"]')).toBeEnabled()
})

test('an empty category catalog is distinct from failure and blocks material writes', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], categoryOptions: { empty: true } })
  await openCatalog(page)
  await expect(page.getByText(/No material categories are available/).first()).toBeVisible()
  await expect(page.locator('.catalog-toolbar').getByRole('combobox', { name: 'Category', exact: true })).toBeDisabled()

  await page.getByRole('button', { name: 'Create material' }).click()
  await expect(page.locator('.catalog-editor').getByText('No material categories are available')).toBeVisible()
  await expect(page.locator('.catalog-editor form button[type="submit"]')).toBeDisabled()
})

test('failed category options can retry without losing material input', async ({ page }) => {
  const fixture = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], categoryOptions: { status: 503 } })
  await openCatalog(page)
  await expect(page.getByText(/Category choices are temporarily unavailable/).first()).toBeVisible()
  await expect(page.locator('.catalog-toolbar').getByRole('combobox', { name: 'Category', exact: true })).toBeDisabled()

  await page.getByRole('button', { name: 'Create material' }).click()
  const editor = page.locator('.catalog-editor')
  await editor.getByRole('textbox', { name: 'Material name', exact: true }).fill('Preserved material draft')
  await expect(editor.getByRole('combobox', { name: 'Category', exact: true })).toBeDisabled()
  await expect(editor.locator('button[type="submit"]')).toBeDisabled()
  fixture.setCategoryOptions({})
  const retry = editor.getByRole('button', { name: 'Retry category options' })
  await retry.focus()
  await expect(retry).toBeFocused()
  await retry.press('Enter')
  await expect(editor.getByRole('combobox', { name: 'Category', exact: true })).toBeEnabled()
  await expect(editor.getByRole('textbox', { name: 'Material name', exact: true })).toHaveValue('Preserved material draft')
})

test('a later category page failure never publishes partial options', async ({ page }) => {
  const fixture = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], categoryOptions: { totalItems: 101, totalPages: 2, failPage: 2, name: 'Partial option' } })
  await openCatalog(page)
  const filter = page.locator('.catalog-toolbar').getByRole('combobox', { name: 'Category', exact: true })
  await expect(page.getByText(/Category choices are temporarily unavailable/).first()).toBeVisible()
  await expect(filter).toBeDisabled()
  await expect(filter.getByRole('option', { name: 'Partial option' })).toHaveCount(0)

  fixture.setCategoryOptions({ name: 'Recovered option' })
  await page.getByRole('button', { name: 'Retry category options' }).click()
  await expect(filter).toBeEnabled()
  await expect(filter.getByRole('option', { name: 'Recovered option' })).toHaveCount(1)
  await filter.selectOption(categoryId)
  await expect(filter).toHaveValue(categoryId)
})

test('obsolete category option requests cannot publish stale choices', async ({ page }) => {
  const fixture = await catalogFixture(page, { categoryOptions: { delay: 300, name: 'Stale option' } })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Account' }).click()
  fixture.setCategoryOptions({ name: 'Fresh option' })
  await page.waitForTimeout(350)
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  const filter = page.locator('.catalog-toolbar').getByRole('combobox', { name: 'Category', exact: true })
  await expect(filter.getByRole('option', { name: 'Fresh option' })).toHaveCount(1)
  await filter.selectOption(categoryId)
  await expect(filter).toHaveValue(categoryId)
  await expect(filter.getByRole('option', { name: 'Stale option' })).toHaveCount(0)
})

test('Procurement Officer completes all four create and edit flows with conditional PATCH', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('New category')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Category created successfully')
  await page.getByRole('button', { name: 'Edit' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Updated category')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Category updated successfully')

  await page.getByRole('button', { name: 'Create material' }).click()
  await page.locator('.catalog-editor form').getByRole('combobox', { name: 'Category', exact: true }).selectOption(categoryId)
  await page.getByRole('textbox', { name: 'Material name', exact: true }).fill('New material')
  await page.getByLabel('Default unit').fill('kg')
  await page.getByLabel(/Specification/).fill('ASTM')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create material' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Material created successfully')
  await page.getByRole('button', { name: 'Edit' }).click()
  await page.getByLabel('Default unit').fill('ton')
  await page.getByLabel(/Specification/).fill('')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Material updated successfully')

  const writes = requests.filter(request => request.method === 'POST' || request.method === 'PATCH')
  expect(writes).toHaveLength(4)
  expect(writes.every(request => request.headers['x-csrf-token'] === 'catalog-csrf')).toBe(true)
  expect(writes[1].headers['if-match']).toBe(categoryEtag)
  expect(writes[1].body).toEqual({ name: 'Updated category' })
  expect(writes[3].headers['if-match']).toBe(materialEtag)
  expect(writes[3].body).toEqual({ defaultUnit: 'ton', specification: null })
})

test('read-only roles receive no catalog write controls', async ({ page }) => {
  await catalogFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER', 'SUPPLIER'] })
  await openCatalog(page)
  await expect(page.getByRole('button', { name: 'Create material' })).toHaveCount(0)
  await page.getByRole('button', { name: 'View details' }).click()
  await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
})

test('live manage-role revocation closes a pending create and ignores its late response', async ({ page }) => {
  const writeStarted = deferred()
  const releaseWrite = deferred()
  const writeCompleted = deferred()
  const fixture = await catalogFixture(page, {
    roles: ['PROCUREMENT_OFFICER'],
    writeResponses: [{ onStart: writeStarted.resolve, waitFor: releaseWrite.promise, onComplete: writeCompleted.resolve }],
  })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Must not reopen')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await writeStarted.promise
  expect(fixture.filter(request => request.method === 'POST')).toHaveLength(1)
  await expect(page.locator('.catalog-editor form button[type="submit"]')).toBeDisabled()

  await revalidateRoles(page, fixture, ['SITE_ENGINEER'])
  await expect(page.getByRole('button', { name: 'Material Catalog' })).toBeEnabled()
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByText('Read-only view')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Create category' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Create category' })).toHaveCount(0)
  releaseWrite.resolve()
  await writeCompleted.promise
  await expect(page.getByText('Category created successfully')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Create category' })).toHaveCount(0)
})

test('live manage-role revocation closes an open material editor', async ({ page }) => {
  const fixture = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'View details' }).click()
  await page.getByRole('button', { name: 'Edit' }).click()
  await expect(page.getByRole('heading', { name: 'Edit material' })).toBeVisible()

  await revalidateRoles(page, fixture, ['SITE_ENGINEER'])
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByText('Read-only view')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Edit material' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
  expect(await page.evaluate(() => document.activeElement?.isConnected)).toBe(true)
  await expect(page.locator('.catalog-editor')).toHaveCount(0)
})

test('losing every catalog role clears catalog content and removes navigation', async ({ page }) => {
  const fixture = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  await revalidateRoles(page, fixture, ['SYSTEM_ADMINISTRATOR'])
  await expect(page.getByRole('button', { name: 'Material Catalog' })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Material catalog' })).toHaveCount(0)
  await expect(page.getByText('Limestone')).toHaveCount(0)
})

test('multi-role revalidation retaining Procurement Officer preserves management capability', async ({ page }) => {
  const fixture = await catalogFixture(page, { roles: ['MANAGER', 'PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  await revalidateRoles(page, fixture, ['SUPPLIER', 'PROCUREMENT_OFFICER'])
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByRole('button', { name: 'Create category' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Create material' })).toBeVisible()
})

test('forms preserve input, prevent no-op and disable duplicate submission', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ delay: 300 }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('Review the highlighted')
  await page.locator('.catalog-editor form input').fill('Kept input')
  const submit = page.locator('.catalog-editor form button[type="submit"]')
  await submit.click()
  await expect(submit).toBeDisabled()
  await submit.click({ force: true })
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Category created successfully')
  expect(requests.filter(request => request.method === 'POST')).toHaveLength(1)
  await page.getByRole('button', { name: 'Edit' }).click()
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('alert')).toContainText('At least one field must be supplied')
})

test('catalog form fields keep stable names, descriptions and validation focus', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  const createCategory = page.getByRole('button', { name: 'Create category' })
  await createCategory.click()
  const name = page.getByRole('textbox', { name: 'Category name', exact: true })
  await expect(name).toBeFocused()
  await expect(name).toHaveAttribute('id', 'catalog-editor-name')
  await expect(name).toHaveAttribute('required', '')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(name).toBeFocused()
  await expect(name).toHaveAccessibleName('Category name')
  await expect(name).toHaveAttribute('aria-invalid', 'true')
  await expect(name).toHaveAttribute('aria-describedby', 'catalog-editor-name-error')
  await expect(page.locator('#catalog-editor-name-error')).toContainText('required')
  await name.fill('Accessible category')
  await expect(name).toHaveAttribute('aria-invalid', 'false')
  await expect(name).not.toHaveAttribute('aria-describedby')
  await page.getByRole('button', { name: 'Cancel' }).click()
  await expect(createCategory).toBeFocused()

  await createCategory.click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Saved category')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Category created successfully')
  await expect(createCategory).toBeFocused()
})

test('material editor exposes unique required fields and keyboard order', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create material' }).click()
  const editor = page.locator('.catalog-editor')
  const category = editor.getByRole('combobox', { name: 'Category', exact: true })
  const name = editor.getByRole('textbox', { name: 'Material name', exact: true })
  const defaultUnit = editor.getByRole('textbox', { name: 'Default unit', exact: true })
  const specification = editor.getByRole('textbox', { name: /Specification/ })
  await expect(category).toBeFocused()
  await expect(category).toHaveAttribute('required', '')
  await category.press('Tab')
  await expect(name).toBeFocused()
  await expect(name).toHaveAttribute('required', '')
  await name.press('Tab')
  await expect(defaultUnit).toBeFocused()
  await expect(defaultUnit).toHaveAttribute('required', '')
  await expect(specification).not.toHaveAttribute('required')
  const ids = await editor.locator('select, input, textarea').evaluateAll(elements => elements.map(element => element.id))
  expect(ids.every(Boolean)).toBe(true)
  expect(new Set(ids).size).toBe(ids.length)
})

test('catalog forms and searches enforce Unicode scalar limits without DOM truncation', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  const astral = '\u{1F600}'
  await openCatalog(page)

  await page.getByRole('button', { name: 'Create category' }).click()
  const categoryName = page.getByRole('textbox', { name: 'Category name', exact: true })
  await expect(categoryName).not.toHaveAttribute('maxlength')
  await categoryName.fill(astral.repeat(100))
  await expect(categoryName).toHaveValue(astral.repeat(100))
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Category created successfully')

  await page.getByRole('button', { name: 'Create category' }).click()
  const invalidCategoryName = page.getByRole('textbox', { name: 'Category name', exact: true })
  await invalidCategoryName.fill(astral.repeat(101))
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('Review the highlighted')
  await expect(page.locator('.catalog-editor form input')).toHaveValue(astral.repeat(101))
  await page.locator('.catalog-editor form input').fill('A'.repeat(101))
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('Review the highlighted')
  await expect(page.locator('.catalog-editor form input')).toHaveValue('A'.repeat(101))
  await page.getByRole('button', { name: 'Cancel' }).click()

  await page.getByRole('button', { name: 'Create material' }).click()
  const materialName = page.getByRole('textbox', { name: 'Material name', exact: true })
  const defaultUnit = page.getByLabel('Default unit')
  const specification = page.getByLabel(/Specification/)
  for (const field of [materialName, defaultUnit, specification]) await expect(field).not.toHaveAttribute('maxlength')
  await page.locator('.catalog-editor form').getByRole('combobox', { name: 'Category', exact: true }).selectOption(categoryId)
  await materialName.fill(astral.repeat(200))
  await defaultUnit.fill(astral.repeat(32))
  await specification.fill(astral.repeat(2000))
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create material' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Material created successfully')

  const materialSearch = page.getByLabel('Search materials')
  await expect(materialSearch).not.toHaveAttribute('maxlength')
  await materialSearch.fill(astral.repeat(200))
  await page.getByRole('button', { name: 'Search' }).click()
  await materialSearch.fill(astral.repeat(201))
  await page.getByRole('button', { name: 'Search' }).click()
  await expect(page.getByRole('heading', { name: 'Catalog request failed' })).toBeVisible()
  await materialSearch.fill(astral.repeat(200))
  await page.getByRole('button', { name: 'Search' }).click()
  await page.getByRole('tab', { name: 'Categories' }).click()
  const categorySearch = page.getByLabel('Search categories')
  await expect(categorySearch).not.toHaveAttribute('maxlength')
  await categorySearch.fill(astral.repeat(100))
  await page.getByRole('button', { name: 'Search' }).click()

  const writes = requests.filter(request => request.method === 'POST')
  expect(writes[0].body.name).toBe(astral.repeat(100))
  expect(writes[1].body.name).toBe(astral.repeat(200))
  expect(writes[1].body.defaultUnit).toBe(astral.repeat(32))
  expect(writes[1].body.specification).toBe(astral.repeat(2000))
  expect(requests.some(request => request.path === '/api/v1/materials' && request.query.search === astral.repeat(200))).toBe(true)
  expect(requests.some(request => request.path === '/api/v1/material-categories' && request.query.search === astral.repeat(100))).toBe(true)
})

test('stale ETag refresh preserves edits and uses the refreshed revision', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ status: 412, code: 'CATALOG_PRECONDITION_FAILED' }, {}] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'View details' }).click()
  await page.getByRole('button', { name: 'Edit' }).click()
  await page.getByRole('textbox', { name: 'Material name', exact: true }).fill('Unsaved draft')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('alert')).toContainText('changed after you opened')
  await page.getByRole('button', { name: 'Refresh current version' }).click()
  await expect(page.getByRole('textbox', { name: 'Material name', exact: true })).toHaveValue('Unsaved draft')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.locator('.catalog-page > .catalog-notice')).toContainText('Material updated successfully')
  const patches = requests.filter(request => request.method === 'PATCH')
  expect(patches).toHaveLength(2)
  expect(patches[1].headers['if-match']).toBe('"m-v1.CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC"')
})

for (const [status, code, expected] of [
  [400, 'CATALOG_INVALID_REQUEST', 'could not be accepted'],
  [403, 'ACCESS_DENIED', 'not authorized'],
  [409, 'MATERIAL_CATEGORY_NAME_CONFLICT', 'conflicts'],
  [413, 'CATALOG_REQUEST_TOO_LARGE', 'too large to send'],
  [415, 'CATALOG_UNSUPPORTED_MEDIA_TYPE', 'supported format'],
  [503, 'CATALOG_UNAVAILABLE', 'temporarily unavailable'],
]) {
  test(`write error ${status} is sanitized and preserves create input`, async ({ page }) => {
    await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ status, code }] })
    await openCatalog(page)
    await page.getByRole('button', { name: 'Create category' }).click()
    await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Preserved value')
    await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
    const alert = page.getByRole('alert')
    await expect(alert).toContainText(expected)
    await expect(alert).toBeFocused()
    await expect(page.getByRole('textbox', { name: 'Category name', exact: true })).toHaveValue('Preserved value')
    await expect(page.getByText('private-problem-title')).toHaveCount(0)
    await expect(page.getByText('private-database-detail')).toHaveCount(0)
  })
}

test('server-side 422 field validation is safe and preserves the invalid draft', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ status: 422, code: 'CATALOG_VALIDATION_FAILED', errors: { name: ['private-server-validation-detail'] } }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  const input = page.getByRole('textbox', { name: 'Category name', exact: true })
  await input.fill('Server rejected value')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('highlighted catalog values')
  await expect(page.getByText('The supplied value is invalid.')).toBeVisible()
  await expect(page.getByText('private-server-validation-detail')).toHaveCount(0)
  await expect(input).toHaveAccessibleName('Category name')
  await expect(input).toBeFocused()
  await expect(input).toHaveAttribute('aria-invalid', 'true')
  await expect(input).toHaveAttribute('aria-describedby', 'catalog-editor-name-error')
  await expect(page.locator('.catalog-editor form input')).toHaveValue('Server rejected value')
})

test('a missing resource during PATCH keeps the draft and does not close the editor', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ status: 404, code: 'CATALOG_RESOURCE_NOT_FOUND' }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'View details' }).click()
  await page.getByRole('button', { name: 'Edit' }).click()
  const input = page.getByRole('textbox', { name: 'Material name', exact: true })
  await input.fill('Missing material draft')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('alert')).toContainText('no longer exists')
  await expect(input).toHaveValue('Missing material draft')
  await expect(page.getByRole('heading', { name: 'Edit material' })).toBeVisible()
})

test('428 is handled on conditional PATCH by refreshing the ETag without resubmission', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ status: 428, code: 'CATALOG_PRECONDITION_REQUIRED' }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'View details' }).click()
  await page.getByRole('button', { name: 'Edit' }).click()
  const input = page.getByRole('textbox', { name: 'Material name', exact: true })
  await input.fill('Preserved after 428')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('alert')).toContainText('current record revision is required')
  await expect(input).toHaveValue('Preserved after 428')
  await page.getByRole('button', { name: 'Refresh current version' }).click()
  await expect(page.locator('.catalog-editor .catalog-notice')).toContainText('latest server version is loaded')
  await expect(input).toHaveValue('Preserved after 428')
  const patches = requests.filter(request => request.method === 'PATCH')
  expect(patches).toHaveLength(1)
  expect(patches[0].headers['if-match']).toBe(materialEtag)
})

test('an uncertain network write outcome is disclosed safely without automatic retry', async ({ page }) => {
  const requests = await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ abort: true }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  const input = page.getByRole('textbox', { name: 'Category name', exact: true })
  await input.fill('Uncertain create')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('outcome could not be confirmed')
  await expect(input).toHaveValue('Uncertain create')
  expect(requests.filter(request => request.method === 'POST')).toHaveLength(1)
})

test('write 401 expires the session and removes the private form', async ({ page }) => {
  await catalogFixture(page, { roles: ['PROCUREMENT_OFFICER'], writeResponses: [{ expire: true }] })
  await openCatalog(page)
  await page.getByRole('button', { name: 'Create category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Session change')
  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Create category' })).toHaveCount(0)
  expect(await page.evaluate(() => document.activeElement?.isConnected)).toBe(true)
})


test('live logout helper waits for server revocation before returning', async ({ page }) => {
  await catalogFixture(page)
  let signedIn = true
  const gate = deferred()
  await page.route('https://buildpro.test/api/v1/me', route => route.fulfill({
    status: signedIn ? 200 : 401, contentType: 'application/json',
    body: JSON.stringify(signedIn ? { user: { id: 'fixture-user', fullName: 'Catalog User', organizationId: 'fixture-org', roles: ['SITE_ENGINEER'] }, session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } } : { code: 'AUTH_REQUIRED' }),
  }))
  await page.route('https://buildpro.test/api/v1/auth/logout', async route => {
    await gate.promise
    signedIn = false
    await route.fulfill({ status: 204 })
  })
  // Exercise the actual helper bytes without importing its private live fixture.
  const source = await readFile(new URL('./catalog.live.spec.js', import.meta.url), 'utf8')
  const helper = source.match(/async function logout\(page\) \{[\s\S]*?\n\}/)?.[0]
  expect(Boolean(helper)).toBe(true)
  const logout = new Function('expect', `${helper}; return logout`)(expect)
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Welcome, Catalog User' })).toBeVisible()
  let completed = false
  const operation = logout(page).then(() => { completed = true })
  try {
    await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
    expect(await page.evaluate(async () => (await fetch('/api/v1/me')).status)).toBe(200)
    expect(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending'))).toBe('1')
    expect(completed).toBe(false)
  } finally { gate.resolve(); await operation }
  expect(completed).toBe(true)
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
  expect(await page.evaluate(async () => (await fetch('/api/v1/me')).status)).toBe(401)
  expect(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending'))).toBeNull()
})

test('Project and Catalog navigation share session and browser history', async ({ page }) => {
  await catalogFixture(page, { roles: ['SITE_ENGINEER'] })
  await page.goto('/')
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect.poll(() => page.evaluate(() => location.pathname)).toBe('/catalog')
  await expect(page.getByRole('heading', { name: 'Material catalog', level: 1 })).toBeVisible()
  await page.getByRole('link', { name: 'Projects', exact: true }).click()
  await expect.poll(() => page.evaluate(() => location.pathname)).toBe('/projects')
  await page.goBack()
  await expect.poll(() => page.evaluate(() => location.pathname)).toBe('/catalog')
  await expect(page.getByRole('heading', { name: 'Material catalog', level: 1 })).toBeVisible()
  await page.getByRole('button', { name: 'Account', exact: true }).click()
  await expect.poll(() => page.evaluate(() => location.pathname)).toBe('/')
  await expect(page.getByRole('heading', { name: 'Welcome, Catalog User' })).toBeVisible()
})
