import { readFile, stat } from 'node:fs/promises'
import { test, expect } from '@playwright/test'

import { isStrongCatalogEtag } from './catalog-live-contract.js'

const fixturePath = process.env.BUILDPRO_LIVE_FIXTURE_FILE
if (!fixturePath) throw new Error('Missing private live fixture file.')
const fixtureInfo = await stat(fixturePath)
if ((fixtureInfo.mode & 0o077) !== 0) throw new Error('The live fixture file must be owner-only.')
const fixture = JSON.parse(await readFile(fixturePath, 'utf8'))
if (fixture.disposableDatabase !== 'buildpro_test_clients18') throw new Error('Invalid disposable fixture marker.')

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

async function openCatalog(page) {
  await page.getByRole('button', { name: 'Material Catalog' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material catalog' })).toBeVisible()
  await expect(page.getByText('Loading category choices')).toHaveCount(0)
}

async function csrf(page) {
  return page.evaluate(async () => {
    const response = await fetch('/api/v1/auth/csrf', { credentials: 'same-origin' })
    if (!response.ok) throw new Error('CSRF bootstrap failed.')
    return (await response.json()).requestToken
  })
}

async function api(page, method, path, { body, etag, csrfToken } = {}) {
  return page.evaluate(async ({ method, path, body, etag, csrfToken }) => {
    const headers = {}
    if (body !== undefined) headers['Content-Type'] = 'application/json'
    if (etag) headers['If-Match'] = etag
    if (csrfToken) headers['X-CSRF-TOKEN'] = csrfToken
    const response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    let responseBody = null
    if (response.status !== 204) {
      try { responseBody = await response.json() } catch { responseBody = null }
    }
    return { status: response.status, etag: response.headers.get('etag'), body: responseBody }
  }, { method, path, body, etag, csrfToken })
}

async function logout(page) {
  const confirmed = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/logout')
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  expect((await confirmed).status()).toBe(204)
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
}

test('real HTTPS authentication keeps the session HttpOnly and rejects a revoked cookie', async ({ page, context }) => {
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  expect((await api(page, 'GET', '/api/v1/materials')).status).toBe(401)

  await login(page, 'procurementOfficer')
  const cookie = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  expect(Boolean(cookie)).toBe(true)
  const cookieMetadata = cookie ? {
    secure: cookie.secure,
    httpOnly: cookie.httpOnly,
    sameSite: cookie.sameSite,
    path: cookie.path,
  } : null
  expect(cookieMetadata).toEqual({ secure: true, httpOnly: true, sameSite: 'Lax', path: '/' })
  expect(await page.evaluate(() => document.cookie.includes('__Host-buildpro-session'))).toBe(false)
  expect(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending'))).toEqual([])
  expect(await page.evaluate(() => Object.keys(sessionStorage))).toEqual([])

  await page.reload()
  await expect(page.getByRole('heading', { name: /^Welcome,/ })).toBeVisible()
  await logout(page)
  try {
    await context.addCookies([cookie])
  } catch {
    throw new Error('Revoked synthetic cookie replay failed; credential-bearing diagnostics suppressed.')
  }
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  expect((await api(page, 'GET', '/api/v1/materials')).status).toBe(401)
})

test('real catalog reads cover details, search, filter, sorting, pagination and ETags', async ({ page }) => {
  await login(page, 'manager')
  await openCatalog(page)
  await expect(page.getByText('Page 1 of 2')).toBeVisible()
  await page.getByRole('button', { name: 'Next' }).click()
  await expect(page.getByText('Page 2 of 2')).toBeVisible()

  await page.getByLabel('Search materials').fill('Search Target')
  const searchResponse = page.waitForResponse(response => response.url().includes('/api/v1/materials?') && response.url().includes('search=Search+Target'))
  await page.getByRole('button', { name: 'Search' }).click()
  expect((await searchResponse).status()).toBe(200)
  const materialRow = page.getByRole('row', { name: /Search Target Aggregate/ })
  await expect(materialRow).toHaveCount(1)
  await materialRow.getByRole('button', { name: 'View details', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Search Target Aggregate' })).toBeVisible()
  const materialDetail = await api(page, 'GET', `/api/v1/materials/${(await api(page, 'GET', '/api/v1/materials?search=Search%20Target&page=1&pageSize=25&sort=name&direction=asc')).body.data[0].materialId}`)
  expect(materialDetail.status).toBe(200)
  expect(isStrongCatalogEtag(materialDetail.etag, 'm-v1')).toBe(true)

  await page.getByRole('button', { name: 'Close details' }).click()
  await page.getByLabel('Search materials').fill('')
  await page.getByRole('button', { name: 'Search' }).click()
  await page.getByRole('combobox', { name: 'Sort by', exact: true }).selectOption('categoryName')
  const sortedResponse = page.waitForResponse(response => {
    const url = new URL(response.url())
    return url.pathname === '/api/v1/materials'
      && url.searchParams.get('sort') === 'categoryName'
      && url.searchParams.get('direction') === 'desc'
      && !url.searchParams.has('materialCategoryId')
  })
  await page.getByRole('combobox', { name: 'Direction', exact: true }).selectOption('desc')
  expect((await sortedResponse).status()).toBe(200)
  const sortedCategories = await page.locator('table tbody tr td:nth-child(2)').allTextContents()
  expect(sortedCategories).toContain('Structural Steel')
  expect(sortedCategories).toContain('Concrete Products')
  expect(sortedCategories.indexOf('Concrete Products')).toBeGreaterThan(sortedCategories.lastIndexOf('Structural Steel'))

  const filteredResponse = page.waitForResponse(response => {
    const url = new URL(response.url())
    return url.pathname === '/api/v1/materials' && Boolean(url.searchParams.get('materialCategoryId'))
  })
  await page.getByRole('combobox', { name: 'Category', exact: true }).selectOption({ label: 'Structural Steel' })
  expect((await filteredResponse).status()).toBe(200)
  // The response can arrive before React commits the filtered rows.
  await expect.poll(async () => {
    const categories = await page.locator('table tbody tr td:nth-child(2)').allTextContents()
    return categories.length > 0 && categories.every(category => category === 'Structural Steel')
  }, { message: 'Rendered catalog rows must all belong to Structural Steel' }).toBe(true)

  await page.getByRole('tab', { name: 'Categories' }).click()
  await page.getByLabel('Search categories').fill('Concrete')
  await page.getByRole('button', { name: 'Search' }).click()
  const categoryRow = page.getByRole('row', { name: /Concrete Products/ })
  await expect(categoryRow).toHaveCount(1)
  await categoryRow.getByRole('button', { name: 'View details', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Concrete Products' })).toBeVisible()
  const categories = await api(page, 'GET', '/api/v1/material-categories?search=Concrete&page=1&pageSize=25&sort=name&direction=asc')
  const categoryDetail = await api(page, 'GET', `/api/v1/material-categories/${categories.body.data[0].materialCategoryId}`)
  expect(categoryDetail.status).toBe(200)
  expect(isStrongCatalogEtag(categoryDetail.etag, 'mc-v1')).toBe(true)
})

test('Procurement Officer performs all four UI writes with CSRF and conditional ETags', async ({ page }) => {
  await login(page, 'procurementOfficer')
  await openCatalog(page)
  const writes = []
  page.on('request', request => {
    if (['POST', 'PATCH'].includes(request.method()) && request.url().includes('/api/v1/material')) {
      const headers = request.headers()
      writes.push({
        method: request.method(),
        hasCsrf: Boolean(headers['x-csrf-token']),
        hasStrongIfMatch: request.method() === 'PATCH' && isStrongCatalogEtag(
          headers['if-match'],
          request.url().includes('/api/v1/material-categories/') ? 'mc-v1' : 'm-v1',
        ),
      })
    }
  })

  await page.getByRole('button', { name: 'Manage categories' }).click()
  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Create category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Live Created Category')
  await page.getByRole('dialog', { name: 'Create category' }).getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByText('Category created successfully.')).toBeVisible()
  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Rename category Live Created Category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Live Updated Category')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByText('Category updated successfully.')).toBeVisible()
  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Close', exact: true }).last().click()

  await page.getByRole('button', { name: 'Create material' }).click()
  await page.getByRole('dialog', { name: 'Create material' }).getByRole('combobox', { name: 'Category', exact: true }).selectOption({ label: 'Live Updated Category' })
  await page.getByRole('textbox', { name: 'Material name', exact: true }).fill('Live Created Material')
  await page.getByRole('textbox', { name: 'Default unit', exact: true }).fill('kg')
  await page.getByRole('textbox', { name: /Specification/ }).fill('Live fixture')
  await page.getByRole('dialog', { name: 'Create material' }).getByRole('button', { name: 'Create material' }).click()
  await expect(page.getByText('Material created successfully.')).toBeVisible()
  await page.getByRole('dialog', { name: 'Live Created Material' }).getByRole('button', { name: 'Edit' }).click()
  await page.getByRole('textbox', { name: 'Default unit', exact: true }).fill('ton')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByText('Material updated successfully.')).toBeVisible()

  expect(writes).toHaveLength(4)
  expect(writes.every(write => write.hasCsrf)).toBe(true)
  expect(writes.filter(write => write.method === 'PATCH').every(write => write.hasStrongIfMatch)).toBe(true)
})

test('real conflicts, stale ETags, missing preconditions and CSRF failures do not overwrite data', async ({ page }) => {
  await login(page, 'procurementOfficer')
  await openCatalog(page)
  await page.getByRole('button', { name: 'Manage categories' }).click()
  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Create category' }).click()
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill(' structural steel ')
  await page.getByRole('dialog', { name: 'Create category' }).getByRole('button', { name: 'Create category' }).click()
  await expect(page.getByRole('alert')).toContainText('already exists')
  await page.getByRole('button', { name: 'Cancel' }).click()

  const token = await csrf(page)
  const created = await api(page, 'POST', '/api/v1/material-categories', { body: { name: 'Live Concurrency Target' }, csrfToken: token })
  expect(created.status).toBe(201)
  const id = created.body.materialCategoryId
  const missingCondition = await api(page, 'PATCH', `/api/v1/material-categories/${id}`, { body: { name: 'Missing condition' }, csrfToken: token })
  expect(missingCondition.status).toBe(428)
  const badCsrf = await api(page, 'PATCH', `/api/v1/material-categories/${id}`, { body: { name: 'Blocked by CSRF' }, etag: created.etag })
  expect(badCsrf.status).toBe(400)

  // The category drawer uses a cached list; reload after the deliberate API insert.
  await page.reload()
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Manage categories' }).click()
  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Rename category Live Concurrency Target' }).click()
  const intervening = await api(page, 'PATCH', `/api/v1/material-categories/${id}`, {
    body: { name: 'Live Concurrent Winner' }, etag: created.etag, csrfToken: token,
  })
  expect(intervening.status).toBe(200)
  await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Live Stale Loser')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByRole('alert')).toContainText('changed after you opened')
  const persisted = await api(page, 'GET', `/api/v1/material-categories/${id}`)
  expect(persisted.body.name).toBe('Live Concurrent Winner')

  const invalidMaterial = await api(page, 'POST', '/api/v1/materials', {
    body: { materialCategoryId: '11111111-1111-1111-1111-111111111111', name: 'Missing category material', defaultUnit: 'kg' },
    csrfToken: token,
  })
  expect(invalidMaterial.status).toBe(422)
})

test('SEC-08 roles use server-authoritative read and write decisions', async ({ page }) => {
  for (const accountName of ['manager', 'siteEngineer', 'supplier']) {
    await login(page, accountName)
    await openCatalog(page)
    const materials = await api(page, 'GET', '/api/v1/materials?page=1&pageSize=25&sort=name&direction=asc')
    const categories = await api(page, 'GET', '/api/v1/material-categories?page=1&pageSize=25&sort=name&direction=asc')
    expect(materials.status).toBe(200)
    expect(categories.status).toBe(200)
    await expect(page.getByRole('row', { name: /Catalog Fixture Material 02/ })).toBeVisible()
    await page.getByRole('tab', { name: 'Categories' }).click()
    await expect(page.getByRole('row', { name: /Structural Steel/ })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Create category' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Create material' })).toHaveCount(0)
    await page.getByRole('button', { name: 'View details' }).first().click()
    await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
    await page.getByRole('button', { name: 'Close details' }).click()
    const token = await csrf(page)
    expect((await api(page, 'POST', '/api/v1/material-categories', { body: { name: `Forbidden ${accountName}` }, csrfToken: token })).status).toBe(403)
    const categoryId = categories.body.data[0].materialCategoryId
    const categoryDetail = await api(page, 'GET', `/api/v1/material-categories/${categoryId}`)
    expect(categoryDetail.status).toBe(200)
    expect((await api(page, 'PATCH', `/api/v1/material-categories/${categoryId}`, {
      body: { name: `Forbidden patch ${accountName}` }, etag: categoryDetail.etag, csrfToken: token,
    })).status).toBe(403)
    await logout(page)
  }

  await login(page, 'systemAdministrator')
  await expect(page.getByRole('button', { name: 'Material Catalog' })).toHaveCount(0)
  expect((await api(page, 'GET', '/api/v1/materials')).status).toBe(403)
  const administratorToken = await csrf(page)
  expect((await api(page, 'POST', '/api/v1/material-categories', { body: { name: 'Forbidden administrator' }, csrfToken: administratorToken })).status).toBe(403)
  await logout(page)

  await login(page, 'multiRole')
  await openCatalog(page)
  await expect(page.getByRole('button', { name: 'Create category' })).toBeVisible()
  const multiRoleToken = await csrf(page)
  expect((await api(page, 'POST', '/api/v1/material-categories', { body: { name: 'Multi-role authorized category' }, csrfToken: multiRoleToken })).status).toBe(201)
})
