import fs from 'node:fs'
import path from 'node:path'
import { expect, test } from '@playwright/test'
import { dashboardViews } from '../src/features/dashboard/dashboardApi.js'
import { fixtureId, projectsFixture } from './project-fixture.js'

// Isolated, synthetic fixtures only: every API call is fulfilled in the browser; no database is used.
const viewports = { desktop: { width: 1440, height: 900 }, tablet: { width: 768, height: 1024 }, mobile: { width: 390, height: 844 } }
const roles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER', 'SUPPLIER']
const shots = process.env.BUILDPRO_REDESIGN_SCREENSHOTS
const switchTo = (page, name) => page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name })
const pageOf = (data = []) => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const categoryId = '0199f2cf-5a5a-7abc-8def-0123456789ab'
const materials = [
  { materialId: '0199f2d0-6b6b-7abc-8def-0123456789ab', materialCategoryId: categoryId, materialCategoryName: 'Aggregates', name: 'Washed limestone 20 mm', defaultUnit: 'ton', specification: null },
  { materialId: '0199f2d0-6b6b-7abc-8def-0123456789ac', materialCategoryId: categoryId, materialCategoryName: 'Aggregates', name: 'Portland cement CEM I 42.5', defaultUnit: 'bag', specification: null },
]

async function workspace(page, role, options = {}) {
  const state = await projectsFixture(page, { roles: [role], ...options })
  state.before = async ({ url, json }) => {
    const path = url.pathname.slice('/api/v1'.length)
    const reply = value => json(value).then(() => true)
    if (path === '/dashboard') {
      const view = url.searchParams.get('role')
      return reply({ role: view, counts: Object.fromEntries(Object.keys(dashboardViews[view]?.metrics ?? {}).map(key => [key, 0])), preview: [] })
    }
    if (path === '/notifications/unread-count') return reply({ count: 0 })
    if (path === '/notifications') return reply({ data: [], nextCursor: null })
    if (path === '/materials') return reply(pageOf(materials))
    if (path === '/material-categories') return reply(pageOf([{ materialCategoryId: categoryId, name: 'Aggregates' }]))
    if (['/conversations', '/purchase-orders', '/supplier/purchase-orders', '/deliveries', '/supplier/deliveries', '/supplier/rfqs'].includes(path)) return reply(pageOf())
    return false
  }
  return state
}

async function expectNoHorizontalOverflow(page) {
  const overflow = await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)
  expect(overflow).toBeLessThanOrEqual(0)
}

const routes = role => role === 'SUPPLIER'
  ? ['/', '/supplier/rfqs', '/supplier/purchase-orders', '/supplier/deliveries', '/notifications', '/messages']
  : ['/', '/dashboard', '/projects', `/projects/${fixtureId(1)}`, '/catalog', '/purchase-orders', '/deliveries', '/notifications', '/messages']

for (const role of roles) {
  for (const [size, viewport] of Object.entries(viewports)) {
    for (const language of ['en', 'ar']) {
      test(`redesign: ${role} screens in ${language} at ${size} render, mirror and fit`, async ({ page }) => {
        test.setTimeout(90_000)
        await page.setViewportSize(viewport)
        await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
        await workspace(page, role)
        for (const path of routes(role)) {
          await page.goto(path)
          await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
          const main = page.locator('main')
          await expect(main.locator('h1, [role="alert"]').first()).toBeVisible()
          await expect(main.locator('.project-state[role="status"], .catalog-feedback[role="status"]')).toHaveCount(0)
          await expectNoHorizontalOverflow(page)
          // Every visible empty-state illustration is decorative and actually loads from the local images folder.
          for (const art of await main.locator('.bp-empty__art').all()) {
            await expect(art).toHaveAttribute('alt', '')
            expect(await art.evaluate(image => image.complete && image.naturalWidth > 0)).toBe(true)
          }
          if (shots) await page.screenshot({ path: `${shots}/${role}-${size}-${language}${path.replace(/\//g, '_')}.png`, fullPage: true })
        }
      })
    }
  }
}

// Collects layout shifts and the largest contentful paint the browser actually observed.
const vitals = page => page.evaluate(() => new Promise(resolve => {
  let cls = 0; let lcp = null
  const shifts = []
  new PerformanceObserver(list => { for (const entry of list.getEntries()) if (!entry.hadRecentInput) { cls += entry.value; shifts.push({ value: Number(entry.value.toFixed(4)), at: Math.round(entry.startTime), sources: entry.sources.map(source => String(source.node?.className || source.node?.nodeName || '?')) }) } }).observe({ type: 'layout-shift', buffered: true })
  new PerformanceObserver(list => { const last = list.getEntries().at(-1); lcp = { time: Math.round(last.startTime), element: last.element?.tagName ?? null, url: last.url || null } }).observe({ type: 'largest-contentful-paint', buffered: true })
  setTimeout(() => resolve({ cls: Number(cls.toFixed(4)), lcp, shifts }), 300)
}))
const imageState = locator => locator.evaluate(image => ({ loaded: image.complete && image.naturalWidth > 0, current: image.currentSrc, alt: image.alt, loading: image.loading, priority: image.fetchPriority }))

test('login shows the optimized local construction photo without layout shift or console errors', async ({ page }) => {
  const errors = []
  // The anonymous session probe answers 401 by design; any other failed request (e.g. a 404 asset) still fails the test.
  page.on('console', message => { if (message.type() === 'error' && !/status of 401/.test(message.text())) errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  await page.setViewportSize(viewports.desktop)
  await projectsFixture(page, { signedIn: false })
  await page.goto('/')
  const photo = page.locator('.auth-context__photo img')
  await expect(photo).toBeVisible()
  await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
  const english = await imageState(photo)
  expect(english.current).toMatch(/\/images\/photos\/authentication\/auth-construction-site-(640|1120)\.avif$/)
  expect(english.alt).toBe('Construction site with scaffolding, formwork and staged building materials')
  expect([english.loading, english.priority]).toEqual(['eager', 'high'])
  await expect(page.locator('.auth-context__photo')).toHaveCSS('transform', 'none')
  const metrics = await vitals(page)
  expect(metrics.cls, JSON.stringify(metrics.shifts)).toBeLessThan(0.02)
  if (process.env.BUILDPRO_REDESIGN_METRICS) fs.writeFileSync(path.join(process.env.BUILDPRO_REDESIGN_METRICS, 'login-vitals.json'), JSON.stringify(metrics, null, 2))
  await expectNoHorizontalOverflow(page)
  if (shots) await page.screenshot({ path: `${shots}/login-desktop-en.png`, fullPage: true })
  await switchTo(page, 'العربية').click()
  await expect(photo).toHaveAttribute('alt', 'موقع بناء به سقالات وقوالب صب ومواد بناء مجهّزة')
  // A real photograph is never mirrored for right-to-left layouts.
  await expect(page.locator('.auth-context__photo')).toHaveCSS('transform', 'none')
  if (shots) await page.screenshot({ path: `${shots}/login-desktop-ar.png`, fullPage: true })
  for (const [size, viewport] of [['tablet', viewports.tablet], ['mobile', viewports.mobile]]) {
    await page.setViewportSize(viewport)
    await expectNoHorizontalOverflow(page)
    if (shots) await page.screenshot({ path: `${shots}/login-${size}-ar.png`, fullPage: true })
  }
  await expect(page.locator('.auth-workflow li').first()).toHaveText('المشاريع والمهام')
  await expect(page.locator('.auth-workflow li').nth(2)).not.toHaveText(/[A-Za-z]/)
  await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', '/images/favicon.svg')
  const favicon = await page.evaluate(async () => {
    const response = await fetch('/images/favicon.svg')
    return { ok: response.ok, type: response.headers.get('content-type') }
  })
  expect(favicon.ok).toBe(true)
  expect(favicon.type).toContain('svg')
  expect(errors).toEqual([])
})

for (const [size, viewport] of [['desktop', viewports.desktop], ['mobile', viewports.mobile]]) {
  test(`a slow session check does not shift the sign-in layout at ${size}`, async ({ page }) => {
    await page.setViewportSize(viewport)
    await projectsFixture(page, { signedIn: false })
    let release; const gate = new Promise(resolve => { release = resolve })
    await page.route('**/api/v1/me', async route => { await gate; await route.fallback() })
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Checking your session' })).toBeVisible()
    release()
    await expect(page.getByLabel('Email address')).toBeVisible()
    const metrics = await vitals(page)
    expect(metrics.cls, JSON.stringify(metrics.shifts)).toBeLessThan(0.01)
  })
}

for (const role of roles) {
  test(`${role} dashboard shows its current architectural identity and visual`, async ({ page }) => {
    await page.setViewportSize(viewports.desktop)
    const state = await workspace(page, role)
    if (role === 'MANAGER') {
      const base = state.before
      state.before = async args => args.url.pathname === '/api/v1/dashboard'
        ? args.json({ role, counts: { ...Object.fromEntries(Object.keys(dashboardViews.MANAGER.metrics).map(key => [key, 0])), overdueTasks: 2, pendingApprovals: 1 }, preview: [] }).then(() => true)
        : base(args)
    }
    await page.goto('/dashboard')
    // Architectural dashboards replaced the legacy shared RoleBanner.
    const hero = page.locator(role === 'MANAGER' ? '.dashboard-hero' : role === 'SITE_ENGINEER' ? '.sw-hero' : '.pcw-hero')
    await expect(hero.getByRole('heading', { level: 1 })).toContainText('Synthetic')
    if (role === 'MANAGER') {
      await expect(hero.getByText('Manager Workspace · Operational Overview', { exact: true })).toBeVisible()
      await expect(hero.locator('svg.dashboard-hero__pattern').first()).toHaveAttribute('aria-hidden', 'true')
      const attention = page.getByRole('region', { name: 'Requires Your Attention' })
      await expect(attention.getByText('1 Pending', { exact: true })).toBeVisible()
      await expect(page.getByRole('region', { name: 'Task Operations' }).getByText('2 Overdue Tasks', { exact: true })).toBeVisible()
    } else {
      await expect(hero.getByText(role === 'SITE_ENGINEER' ? 'Field Operations Readiness' : role === 'SUPPLIER' ? 'Supplier Workspace' : 'Procurement Officer Workspace', { exact: true })).toBeVisible()
      const photo = hero.locator('figure img').first()
      await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
      const visual = await imageState(photo)
      expect(visual.alt).toBe('')
      expect(new URL(visual.current).origin).toBe(new URL(page.url()).origin)
    }
    await expectNoHorizontalOverflow(page)
    expect((await vitals(page)).cls).toBeLessThan(0.02)
  })
}

test('shipment detail shows the real delivery lifecycle as an accessible timeline', async ({ page }) => {
  const deliveryId = fixtureId(812)
  const shipment = { deliveryId, order: { purchaseOrderId: fixtureId(810), poNumber: 'PO-SYNTHETIC-0810', rfqTitle: 'Harbor extension', supplierName: 'Atlas Supply' },
    status: 'DELIVERED', expectedDeliveryDate: '2026-12-01', dispatchedAt: '2026-11-28T08:00:00Z', deliveredAt: '2026-11-29T09:30:00Z', itemCount: 2, confirmedCount: 1 }
  const item = (n, received) => ({ deliveryItemId: fixtureId(820 + n), purchaseOrderItemId: fixtureId(830 + n), materialName: 'Cement ' + n, unit: 'bag',
    shippedQuantity: '3.000', receivedQuantity: received ? '3.000' : null, acceptedQuantity: received ? '3.000' : null,
    receivedAt: received ? '2026-11-29T10:00:00Z' : null, receiverName: received ? 'Site Engineer' : null, discrepancies: [] })
  for (const [language, viewport] of [['en', viewports.desktop], ['ar', viewports.mobile]]) {
    await page.setViewportSize(viewport)
    await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
    // Shared timeline regression: the single-role receiving workspace has its own tests.
    const state = await projectsFixture(page, { roles: ['SITE_ENGINEER', 'PROCUREMENT_OFFICER'] })
    state.before = async ({ url, method, json }) => url.pathname === '/api/v1/deliveries/' + deliveryId && method === 'GET'
      ? json({ shipment, items: [item(1, true), item(2, false)], canReceive: true, canDispatch: false, fulfillment: [] }, 200, { ETag: '"delivery-v1.' + '0'.repeat(63) + '1"' }).then(() => true)
      : false
    await page.goto('/deliveries/' + deliveryId)
    const timeline = page.getByRole('list', { name: language === 'ar' ? 'تقدّم الشحنة' : 'Shipment progress' })
    await expect(timeline.getByRole('listitem')).toHaveCount(4)
    await expect(timeline.locator('[aria-current="step"]')).toHaveCount(1)
    await expect(timeline.locator('[aria-current="step"]')).toContainText(language === 'ar' ? 'تم الاستلام في الموقع' : 'Received on site')
    await expect(timeline.locator('.bp-timeline__step--done')).toHaveCount(3)
    await expect(timeline.locator('time')).toHaveCount(2)
    await expectNoHorizontalOverflow(page)
    if (shots) await page.screenshot({ path: `${shots}/shipment-timeline-${language}.png`, fullPage: true })
  }
})

test('the top-bar breadcrumb stays on the reading-start side in both directions', async ({ page }) => {
  await page.setViewportSize(viewports.desktop)
  await workspace(page, 'MANAGER')
  await page.goto('/projects')
  const edges = async () => {
    const bar = await page.locator('.topbar').boundingBox(); const crumb = await page.locator('.topbar__breadcrumb').boundingBox()
    return { start: crumb.x - bar.x, end: bar.x + bar.width - (crumb.x + crumb.width) }
  }
  expect((await edges()).start).toBeLessThanOrEqual(32)
  await switchTo(page, 'العربية').click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  // The shell offset animates for 200 ms when the direction flips; measure the settled layout.
  await expect.poll(async () => (await edges()).end).toBeLessThanOrEqual(32)
})

test('catalog table is a full data table on desktop and tablet, and labelled row cards on phones', async ({ page }) => {
  // Shared catalog regression; the single-role Catalog Studio is covered separately.
  await workspace(page, 'PROCUREMENT_OFFICER', { roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] })
  const table = page.getByRole('table', { name: /^(Shared materials|المواد المشتركة)$/ })
  const firstRow = table.locator('tbody tr').first()

  for (const viewport of [viewports.desktop, viewports.tablet]) {
    await page.setViewportSize(viewport)
    await page.goto('/catalog')
    await expect(table.locator('thead')).toBeVisible()
    await expect(firstRow).toHaveCSS('display', 'table-row')
    await expectNoHorizontalOverflow(page)
  }

  await page.setViewportSize(viewports.mobile)
  await page.goto('/catalog')
  await switchTo(page, 'العربية').click()
  await expect(firstRow).toHaveCSS('display', 'grid')
  expect((await table.locator('thead').boundingBox()).height).toBeLessThanOrEqual(1)
  // Semantic table roles and cell labels remain available to assistive technology.
  await expect(table.getByRole('columnheader', { name: 'الفئة' })).toHaveCount(1)
  const label = await firstRow.locator('td[data-label]').first().evaluate(cell => getComputedStyle(cell, '::before').content)
  expect(label).toBe('"الفئة"')
  const action = firstRow.getByRole('button', { name: 'عرض التفاصيل' })
  expect((await action.boundingBox()).height).toBeGreaterThanOrEqual(44)
  await expectNoHorizontalOverflow(page)
})

test('empty Project list uses the shared illustrated empty state in both languages', async ({ page }) => {
  await page.setViewportSize(viewports.mobile)
  await workspace(page, 'MANAGER', { empty: true })
  await page.goto('/projects')
  const empty = page.locator('main .bp-empty')
  await expect(empty.getByRole('heading', { level: 2, name: 'No Projects found' })).toBeVisible()
  await expect(empty.locator('img')).toHaveAttribute('src', '/images/empty-records.svg')
  await switchTo(page, 'العربية').click()
  await expect(empty.getByRole('heading', { level: 2 })).not.toHaveText(/[A-Za-z]/)
  await expectNoHorizontalOverflow(page)
})

test('switching language on the catalog keeps the typed search and the selected tab', async ({ page }) => {
  // Shared catalog regression; the single-role Catalog Studio is covered separately.
  await workspace(page, 'PROCUREMENT_OFFICER', { roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] })
  await page.goto('/catalog')
  await page.getByRole('tab', { name: 'Categories' }).click()
  await page.getByRole('searchbox', { name: 'Search categories' }).fill('Aggreg')
  await switchTo(page, 'العربية').click()
  await expect(page.getByRole('tab', { name: 'الفئات' })).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('searchbox')).toHaveValue('Aggreg')
  await expect(page).toHaveURL(/\/catalog$/)
})

const coverPhotos = { MANAGER: 'role-manager-skyline', SITE_ENGINEER: 'role-site-engineer-plans', PROCUREMENT_OFFICER: 'role-procurement-warehouse', SUPPLIER: 'role-supplier-mixer-truck' }
const roleBadges = { MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier' }
for (const role of roles) {
  for (const language of ['en', 'ar']) {
    test(`Account cover for ${role} in ${language} uses its role photo in the shared system`, async ({ page }) => {
      await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
      const photoRequests = []
      page.on('request', request => { if (request.url().includes('/images/photos/')) photoRequests.push(new URL(request.url()).pathname) })
      await projectsFixture(page, { roles: [role] })
      for (const [size, viewport] of Object.entries(viewports)) {
        await page.setViewportSize(viewport)
        await page.goto('/')
        const cover = page.locator(role === 'MANAGER' ? 'main .aw-cover' : 'main .bp-role-banner--cover')
        if (role === 'MANAGER') {
          await expect(cover.getByRole('heading', { level: 1 })).toContainText('Synthetic')
          const badge = cover.locator('.aw-badges')
          if (language === 'en') await expect(badge).toHaveText('Manager')
          else await expect(badge).not.toHaveText(/[A-Za-z]/)
          const photo = cover.locator('picture.aw-cover__image img')
          await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
          expect((await imageState(photo)).alt).toBe('')
          expect((await imageState(photo)).current).toMatch(/\/images\/photos\/roles\/role-manager-skyline-(800|1600)\.(avif|webp)$/)
          await expectNoHorizontalOverflow(page)
          continue
        }
        await expect(cover).toHaveAttribute('data-role', role)
        await expect(cover.getByRole('heading', { level: 1 })).toContainText(language === 'ar' ? /مرحب/ : /^Welcome, /)
        const badge = cover.locator('.bp-role-banner__badge')
        if (language === 'en') await expect(badge).toHaveText(roleBadges[role])
        else await expect(badge).not.toHaveText(/[A-Za-z]/)
        const photo = cover.locator('img')
        await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
        const state = await imageState(photo)
        expect(state.alt).toBe('')
        expect(state.current).toMatch(new RegExp(`/images/photos/roles/${coverPhotos[role]}-(800|1600)[.]avif$`))
        // The overlay keeps cover text readable: the heading stays white on the dark band.
        await expect(cover.getByRole('heading', { level: 1 })).toHaveCSS('color', 'rgb(255, 255, 255)')
        expect((await vitals(page)).cls).toBeLessThan(0.02)
        await expectNoHorizontalOverflow(page)
        if (shots) await page.screenshot({ path: `${shots}/account-${role}-${size}-${language}.png`, fullPage: true })
      }
      // Same image per role at every size: only AVIF variants of this role's cover are ever requested.
      expect(photoRequests.length).toBeGreaterThan(0)
      for (const path of photoRequests) expect(path).toMatch(new RegExp(`/${coverPhotos[role]}-(800|1600)[.]avif$`))
    })
  }
}

test('accounts without a business role get the same cover system without a photo', async ({ page }) => {
  await projectsFixture(page, { roles: ['SYSTEM_ADMINISTRATOR'] })
  await page.goto('/')
  const cover = page.locator('main .bp-role-banner--cover')
  await expect(cover).toHaveClass(/bp-role-banner--plain/)
  await expect(cover.locator('img')).toHaveCount(0)
  await expect(cover.locator('.bp-role-banner__badge')).toHaveCount(0)
  await expect(cover.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Assigned roles' })).toContainText('System Administrator')
})
