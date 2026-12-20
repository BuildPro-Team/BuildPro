import { test, expect } from '@playwright/test'

const userId = '11111111-2222-4333-8444-555555555555'
const avatar = '/api/v1/images/avatars/' + userId
const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGPwmHQBAALQAatHUDA8AAAAAElFTkSuQmCC', 'base64')

async function fixture(page, { denyDownload = false } = {}) {
  let hasImage = denyDownload
  let revision = hasImage ? '"uploaded"' : '"none"'
  const writes = []
  const imageRequests = []
  const json = (route, value, status = 200) => route.fulfill({ status, json: value })
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request()
    const url = new URL(request.url())
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch('http://127.0.0.1:5181' + url.pathname + url.search)
      return route.fulfill({ status: response.status,
        contentType: response.headers.get('Content-Type') || 'text/plain', body: Buffer.from(await response.arrayBuffer()) })
    }
    if (url.pathname.startsWith('/api/v1/images/')) imageRequests.push(request.method())
    if (url.pathname === '/api/v1/me') return json(route, {
      user: { id: userId, fullName: 'Image Fixture', roles: ['MANAGER', 'SITE_ENGINEER'], organizationId: null },
      session: { idleExpiresAtUtc: new Date(Date.now() + 600000).toISOString(),
        absoluteExpiresAtUtc: new Date(Date.now() + 3600000).toISOString() },
    })
    if (url.pathname === '/api/v1/auth/csrf') return json(route, { requestToken: 'synthetic-image-request' })
    const status = () => json(route, { hasImage, canWrite: !denyDownload, revision })
    if (url.pathname === avatar + '/status') return status()
    if (url.pathname !== avatar) return json(route, {}, 404)
    if (request.method() === 'GET') return denyDownload ? json(route, {}, 404)
      : route.fulfill({ status: 200, contentType: 'image/png', headers: { 'Cache-Control': 'no-store' }, body: pixel })
    writes.push({ method: request.method(), revision: request.headers()['if-match'],
      csrf: request.headers()['x-csrf-token'], mediaType: request.headers()['content-type'], bytes: request.postDataBuffer() })
    hasImage = request.method() === 'PUT'
    revision = hasImage ? '"uploaded"' : '"none"'
    return status()
  })
  return { writes, imageRequests }
}

if (process.env.VITE_BUILDPRO_RECORD_IMAGES_PREVIEW === 'true') {
  test('uploads and removes an avatar with CSRF and the current image revision', async ({ page }) => {
    const { writes } = await fixture(page)
    await page.goto('/')
    const card = page.locator('.account-card')
    await expect(card.getByRole('button', { name: 'Choose image' })).toBeVisible()
    await card.locator('input[type=file]').setInputFiles({ name: 'fixture.png', mimeType: 'image/png', buffer: pixel })
    await expect(card.getByRole('img', { name: 'Image preview' })).toBeVisible()
    await card.getByRole('button', { name: 'Save image' }).click()
    await expect(card.getByRole('img', { name: 'Profile image' })).toBeVisible()
    await card.getByRole('button', { name: 'Remove image' }).click()
    await expect(card.getByRole('img', { name: 'Profile image' })).toHaveCount(0)
    expect(writes).toEqual([
      { method: 'PUT', revision: '"none"', csrf: 'synthetic-image-request', mediaType: 'image/png', bytes: pixel },
      { method: 'DELETE', revision: '"uploaded"', csrf: 'synthetic-image-request', mediaType: undefined, bytes: null },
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
