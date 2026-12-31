import { test, expect } from '@playwright/test'
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

const userId = '11111111-2222-4333-8444-555555555555'
const orgId = fixtureId(2)
const avatar = '/api/v1/images/avatars/' + userId
const logo = '/api/v1/images/organizations/' + orgId
const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGPwmHQBAALQAatHUDA8AAAAAElFTkSuQmCC', 'base64')
const upload = { name: 'fixture.png', mimeType: 'image/png', buffer: pixel }
const pageOf = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const material = { materialId: fixtureId(21), materialCategoryId: fixtureId(22), materialCategoryName: 'Aggregates',
  name: 'Limestone', defaultUnit: 'kg', specification: 'Washed', availabilityStatus: 'AVAILABLE' }
const supplier = { supplierId: fixtureId(23), companyName: 'North Supplier' }

async function replyRecord(json, data, headers) {
  await json(data, 200, headers)
  return true
}

async function imageFixture(page, records) {
  const writes = []
  const imageRequests = []
  await page.route('https://buildpro.test/api/v1/images/**', async route => {
    const request = route.request()
    const { pathname } = new URL(request.url())
    const method = request.method()
    imageRequests.push({ path: pathname, method })
    const status = pathname.endsWith('/status')
    const path = status ? pathname.slice(0, -'/status'.length) : pathname
    const record = records[path]
    const denied = () => route.fulfill({ status: 404, json: { code: 'IMAGE_NOT_FOUND' } })
    if (!record) return denied()
    const details = () => route.fulfill({ json: { hasImage: record.hasImage, canWrite: record.canWrite, revision: record.revision } })
    if (status) return details()
    if (method === 'GET') return record.hasImage && !record.denyDownload
      ? route.fulfill({ contentType: 'image/png', headers: { 'Cache-Control': 'no-store' }, body: pixel })
      : denied()

    const headers = request.headers()
    writes.push({ path, method, revision: headers['if-match'], csrf: headers['x-csrf-token'],
      mediaType: headers['content-type'], bytes: request.postDataBuffer() })
    if (!record.canWrite) return denied()
    if (headers['if-match'] !== record.revision) return route.fulfill({ status: 412, json: {} })
    if (record.failWrite) return route.fulfill({ status: 503, json: { code: 'IMAGE_STORAGE_UNAVAILABLE' } })
    record.hasImage = method === 'PUT'
    record.revision = record.hasImage ? '"uploaded"' : '"none"'
    return details()
  })
  return { writes, imageRequests }
}

async function fixture(page, { denyDownload = false, organizationLogo = false } = {}) {
  const json = (route, value, status = 200) => route.fulfill({ status, json: value })
  await page.route('https://buildpro.test/**', async route => {
    const url = new URL(route.request().url())
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch('http://127.0.0.1:5181' + url.pathname + url.search)
      return route.fulfill({ status: response.status,
        contentType: response.headers.get('Content-Type') || 'text/plain', body: Buffer.from(await response.arrayBuffer()) })
    }
    if (url.pathname === '/api/v1/me') return json(route, {
      user: { id: userId, fullName: 'Image Fixture', roles: ['MANAGER', 'SITE_ENGINEER'],
        organizationId: organizationLogo ? orgId : null },
      session: { idleExpiresAtUtc: new Date(Date.now() + 600000).toISOString(),
        absoluteExpiresAtUtc: new Date(Date.now() + 3600000).toISOString() },
    })
    if (url.pathname === '/api/v1/auth/csrf') return json(route, { requestToken: 'synthetic-image-request' })
    return json(route, {}, 404)
  })
  const records = { [avatar]: { hasImage: denyDownload, canWrite: !denyDownload,
    denyDownload, revision: denyDownload ? '"uploaded"' : '"none"' } }
  if (organizationLogo) records[logo] = { hasImage: true, canWrite: false, revision: '"logo"' }
  return imageFixture(page, records)
}

async function expectImage(image, path, revision) {
  await expect(image).toHaveAttribute('src', `${path}?revision=${encodeURIComponent(revision)}`)
  await expect.poll(() => image.evaluate(element => element.naturalWidth)).toBeGreaterThan(0)
}

if (process.env.VITE_BUILDPRO_RECORD_IMAGES_PREVIEW === 'true') {
  test('uploads and removes an avatar with CSRF and displays a read-only organization logo', async ({ page }) => {
    const { writes } = await fixture(page, { organizationLogo: true })
    await page.goto('/')
    const card = page.locator('.account-card')
    await expectImage(card.getByRole('img', { name: 'Organization logo' }), logo, '"logo"')
    await expect(card.getByRole('button', { name: 'Choose image' })).toHaveCount(1)
    await card.locator('input[type=file]').setInputFiles(upload)
    await expect(card.getByRole('img', { name: 'Image preview' })).toBeVisible()
    await card.getByRole('button', { name: 'Save image' }).click()
    await expect(card.getByRole('img', { name: 'Profile image' })).toBeVisible()
    await card.getByRole('button', { name: 'Remove image' }).click()
    await expect(card.getByRole('img', { name: 'Profile image' })).toHaveCount(0)
    expect(writes).toEqual([
      { path: avatar, method: 'PUT', revision: '"none"', csrf: 'synthetic-image-request', mediaType: 'image/png', bytes: pixel },
      { path: avatar, method: 'DELETE', revision: '"uploaded"', csrf: 'synthetic-image-request', mediaType: undefined, bytes: null },
    ])
  })

  test('uses the fallback after an image download is denied and hides write controls', async ({ page }) => {
    await fixture(page, { denyDownload: true })
    const denied = page.waitForResponse(response => new URL(response.url()).pathname === avatar && response.status() === 404)
    await page.goto('/')
    await denied
    await expect(page.getByRole('heading', { name: 'Welcome, Image Fixture' })).toBeVisible()
    await expect(page.locator('.topbar__avatar')).toHaveText('IF')
    await expect(page.locator('.account-card').getByRole('img', { name: 'Profile image' })).toHaveCount(0)
    await expect(page.locator('.account-card').getByRole('button', { name: /Choose|Remove image/ })).toHaveCount(0)
  })

  test('Project image refreshes a stale replacement and preserves the saved image when removal fails', async ({ page }) => {
    await projectsFixture(page)
    const projectId = fixtureId(1)
    const path = `/api/v1/images/projects/${projectId}`
    const record = { hasImage: true, canWrite: true, revision: '"project-original"' }
    const { writes } = await imageFixture(page, { [path]: record })
    await page.goto(`/projects/${projectId}`)
    const image = page.getByRole('img', { name: 'Project image' })
    await expectImage(image, path, '"project-original"')
    const controls = page.locator('.bp-image-controls')
    await controls.locator('input[type=file]').setInputFiles(upload)
    await expect(controls.getByRole('img', { name: 'Image preview' })).toBeVisible()

    record.revision = '"project-newer"'
    await controls.getByRole('button', { name: 'Save image' }).click()
    await expect(controls.getByRole('status')).toHaveText('The image changed. Review it before trying again.')
    await expectImage(image, path, '"project-newer"')
    await expect(controls.getByRole('img', { name: 'Image preview' })).toBeVisible()
    expect(writes).toEqual([
      { path, method: 'PUT', revision: '"project-original"', csrf: 'synthetic-bound-csrf', mediaType: 'image/png', bytes: pixel },
    ])

    await controls.getByRole('button', { name: 'Save image' }).click()
    await expectImage(image, path, '"uploaded"')
    await expect(controls.getByRole('img', { name: 'Image preview' })).toHaveCount(0)
    record.failWrite = true
    await controls.getByRole('button', { name: 'Remove image' }).click()
    await expect(controls.getByRole('status')).toHaveText('The image could not be saved. Try again.')
    await expectImage(image, path, '"uploaded"')
    await expect(controls.getByRole('button', { name: 'Remove image' })).toBeEnabled()
    expect(writes.slice(1)).toEqual([
      { path, method: 'PUT', revision: '"project-newer"', csrf: 'synthetic-bound-csrf', mediaType: 'image/png', bytes: pixel },
      { path, method: 'DELETE', revision: '"uploaded"', csrf: 'synthetic-bound-csrf', mediaType: undefined, bytes: null },
    ])
  })

  test('Material details keep the catalog usable on a denied image download and clear the previous image', async ({ page }) => {
    const state = await projectsFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
    const deniedMaterial = { ...material, materialId: fixtureId(24), name: 'Sandstone' }
    state.before = ({ url, json }) => {
      const path = url.pathname
      if (path === '/api/v1/material-categories') {
        return replyRecord(json, pageOf([{ materialCategoryId: material.materialCategoryId, name: material.materialCategoryName }]))
      }
      if (path === '/api/v1/materials') return replyRecord(json, pageOf([material, deniedMaterial]))
      const selected = [material, deniedMaterial].find(item => path === '/api/v1/materials/' + item.materialId)
      return selected ? replyRecord(json, selected, { ETag: fixtureTag('m-v1', 'A') }) : false
    }
    const materialPath = '/api/v1/images/materials/' + material.materialId
    const deniedPath = '/api/v1/images/materials/' + deniedMaterial.materialId
    await imageFixture(page, {
      [materialPath]: { hasImage: true, canWrite: true, revision: '"limestone"' },
      [deniedPath]: { hasImage: true, canWrite: false, denyDownload: true, revision: '"sandstone"' },
    })

    await page.goto('/catalog')
    await page.getByRole('button', { name: 'View details for Limestone' }).click()
    const detail = page.getByRole('dialog')
    await expectImage(detail.getByRole('img', { name: 'Material image' }), materialPath, '"limestone"')
    await expect(detail.getByRole('button', { name: 'Choose replacement' })).toBeVisible()

    const denied = page.waitForResponse(response => new URL(response.url()).pathname === deniedPath && response.status() === 404)
    await detail.getByRole('button', { name: 'Close details' }).click()
    await page.getByRole('button', { name: 'View details for Sandstone' }).click()
    await denied
    await expect(detail.getByRole('heading', { name: 'Sandstone' })).toBeVisible()
    await expect(detail.getByText('Washed')).toBeVisible()
    await expect(detail.getByRole('img', { name: 'Material image' })).toHaveCount(0)
    await expect(detail.getByRole('button', { name: /Choose|Remove image/ })).toHaveCount(0)
  })

  test('Supplier owner removal targets the listing and refreshes both image surfaces', async ({ page }) => {
    const state = await projectsFixture(page, { roles: ['SUPPLIER'] })
    const listing = { supplierMaterialId: fixtureId(25), materialId: material.materialId,
      availabilityStatus: 'AVAILABLE', supplierProductCode: null, productDescription: null }
    const catalog = '/api/v1/suppliers/me'
    await page.route('https://buildpro.test' + catalog, route => route.fulfill({
      json: { ...supplier, status: 'ACTIVE' }, headers: { ETag: fixtureTag('sc-v1', 'A') },
    }))
    state.before = ({ url, json }) => {
      const path = url.pathname
      if (path === catalog + '/materials') return replyRecord(json, pageOf([listing]))
      if (path === catalog + '/materials/' + listing.supplierMaterialId) return replyRecord(json, listing, { ETag: fixtureTag('sc-v1', 'A') })
      return path === '/api/v1/materials/' + material.materialId ? replyRecord(json, material, { ETag: fixtureTag('m-v1', 'A') }) : false
    }
    const path = '/api/v1/images/supplier-products/' + listing.supplierMaterialId
    const { writes } = await imageFixture(page, { [path]: { hasImage: true, canWrite: true, revision: '"listing"' } })
    await page.goto('/supplier-catalog/listings')
    const results = page.getByRole('list', { name: 'Your material listings' })
    await expectImage(results.getByRole('img', { name: 'Product image' }), path, '"listing"')
    await expect(results.getByRole('button', { name: /Choose|Remove image/ })).toHaveCount(0)
    await page.getByRole('button', { name: 'Edit listing: Limestone' }).click()
    const editor = page.getByRole('dialog', { name: /Edit listing/ })
    await expectImage(editor.getByRole('img', { name: 'Product image' }), path, '"listing"')
    await editor.getByRole('button', { name: 'Remove image' }).click()
    await expect(editor.getByRole('button', { name: 'Choose image' })).toBeVisible()
    await expect(page.getByRole('img', { name: 'Product image' })).toHaveCount(0)
    await expect(results.getByRole('heading', { name: 'Limestone' })).toBeVisible()
    expect(writes).toEqual([
      { path, method: 'DELETE', revision: '"listing"', csrf: 'synthetic-bound-csrf', mediaType: undefined, bytes: null },
    ])
  })

  test('Buyer listing images stay scoped to the supplier and material when switching suppliers', async ({ page }) => {
    const state = await projectsFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
    const otherSupplier = { supplierId: fixtureId(26), companyName: 'South Supplier' }
    state.before = ({ url, json }) => {
      const path = url.pathname
      if (path === '/api/v1/suppliers') return replyRecord(json, pageOf([supplier, otherSupplier]))
      for (const entry of [supplier, otherSupplier]) {
        const supplierPath = '/api/v1/suppliers/' + entry.supplierId
        if (path === supplierPath) return replyRecord(json, entry)
        if (path === supplierPath + '/materials') return replyRecord(json, pageOf([material]))
      }
      return false
    }
    const path = `/api/v1/images/supplier-products/${supplier.supplierId}/materials/${material.materialId}`
    const deniedPath = `/api/v1/images/supplier-products/${otherSupplier.supplierId}/materials/${material.materialId}`
    const { imageRequests } = await imageFixture(page, { [path]: { hasImage: true, canWrite: false, revision: '"buyer-listing"' } })

    await page.goto('/supplier-catalog')
    await page.getByRole('link', { name: 'North Supplier' }).click()
    const results = page.getByRole('list', { name: 'Supplier materials' })
    await expectImage(results.getByRole('img', { name: 'Product image' }), path, '"buyer-listing"')
    await expect(results.getByRole('button', { name: /Choose|Remove image/ })).toHaveCount(0)

    await page.getByRole('link', { name: 'Back to suppliers' }).click()
    const denied = page.waitForResponse(response => new URL(response.url()).pathname === deniedPath + '/status' && response.status() === 404)
    await page.getByRole('link', { name: 'South Supplier' }).click()
    await denied
    await expect(results.getByRole('heading', { name: 'Limestone' })).toBeVisible()
    await expect(results.getByRole('img', { name: 'Product image' })).toHaveCount(0)
    await expect(results.getByRole('button', { name: /Choose|Remove image/ })).toHaveCount(0)
    expect(imageRequests.some(request => request.path === deniedPath)).toBe(false)
  })
} else {
  test('the normal production build keeps the fallback and makes no image requests', async ({ page }) => {
    const { imageRequests } = await fixture(page)
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Welcome, Image Fixture' })).toBeVisible()
    await expect(page.locator('.topbar__avatar')).toHaveText('IF')
    await expect(page.getByRole('button', { name: 'Choose image' })).toHaveCount(0)
    expect(imageRequests).toEqual([])
  })
}
