import { expect, test } from '@playwright/test'
import { dashboardViews } from '../src/features/dashboard/dashboardApi.js'
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

// Architectural UI: the seven reference screens (Premium Login, Executive Dashboard, Projects Portfolio,
// Project Details, Explorations A–C) in English and Arabic. Synthetic in-browser fixtures only; no database.
// Set BUILDPRO_ARCHITECTURAL_SCREENSHOTS to a folder to keep full-page screenshots for visual comparison.
const shots = process.env.BUILDPRO_ARCHITECTURAL_SCREENSHOTS
const desktop = { width: 1440, height: 1024 }
const mobile = { width: 390, height: 844 }
const languages = ['en', 'ar']
const switchTo = (page, name) => page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name })
const pageOf = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const projectId = fixtureId(1)
const rfqIds = [fixtureId(301), fixtureId(302), fixtureId(303)]
const requestIds = [fixtureId(401), fixtureId(402), fixtureId(403)]

const managerCounts = {
  activeProjects: 4, completedProjects: 2, tasksNotStarted: 18, tasksInProgress: 24, tasksCompleted: 42, overdueTasks: 3,
  pendingApprovals: 3, approvedRequests: 9, openRfqs: 12, ordersAwaitingFulfillment: 5, inTransitShipments: 3, overdueShipments: 1,
}
const officerCounts = { approvedRequests: 9, draftRfqs: 4, openRfqs: 12, submittedQuotations: 18, issuedOrders: 7, ordersAwaitingFulfillment: 5 }
const extraProjects = ['Synthetic Riverside Depot', 'Synthetic Northgate Annex', 'Synthetic Quayside Works']
const rfq = (index, overrides = {}) => ({
  rfqId: rfqIds[index], projectId, title: ['Synthetic Steel Package', 'Synthetic Glazing Units', 'Synthetic Concrete Supply'][index],
  currencyCode: index === 1 ? 'EUR' : 'USD', status: 'ISSUED', submissionDeadline: `2027-0${index + 1}-15T00:00:00Z`,
  items: [], sources: [], suppliers: [], canEdit: false, canIssue: false, canCancel: false, ...overrides,
})
const request = (index, status) => ({
  materialRequestId: requestIds[index], projectId, requestedByUserId: fixtureId(20 + index), requestedByName: `Synthetic Engineer ${index + 1}`,
  status, requiredDate: '2027-01-1' + index, createdAt: '2026-11-0' + (index + 1) + 'T08:00:00Z', taskId: null, itemCount: index + 2,
})
const task = (index, status) => ({
  taskId: fixtureId(501 + index), projectId, title: `Synthetic inspection ${index + 1}`, status, dueDate: '2027-01-2' + index,
  assignedToUserId: fixtureId(20 + index), assigneeName: `Synthetic Engineer ${index + 1}`, canManage: false, canOperate: false,
})

async function workspace(page, roles, { language = 'en' } = {}) {
  await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
  const state = await projectsFixture(page, { roles })
  extraProjects.forEach((name, index) => state.projects.push({ ...state.projects[0], projectId: fixtureId(600 + index), name, status: index === 2 ? 'COMPLETED' : 'ACTIVE', createdAt: `2026-0${7 + index}-12T00:00:00Z`, etag: fixtureTag('p-v1', 700 + index) }))
  state.before = async ({ url, method, json }) => {
    const path = url.pathname.slice('/api/v1'.length)
    const reply = (value, status = 200, headers = {}) => json(value, status, headers).then(() => true)
    if (method !== 'GET') return false
    if (path === '/dashboard') {
      const role = url.searchParams.get('role')
      const counts = role === 'MANAGER' ? managerCounts : role === 'PROCUREMENT_OFFICER' ? officerCounts : Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 1]))
      const preview = role === 'MANAGER' ? requestIds.map((id, index) => ({ id, title: `Synthetic request ${index + 1}` }))
        : role === 'PROCUREMENT_OFFICER' ? rfqIds.map((id, index) => ({ id, title: rfq(index).title })) : []
      return reply({ role, counts, preview })
    }
    if (path === '/notifications/unread-count') return reply({ count: 2 })
    if (path === `/projects/${projectId}/tasks`) return reply({ ...pageOf([task(0, 'IN_PROGRESS'), task(1, 'NOT_STARTED')]), canCreate: false })
    if (path === `/projects/${projectId}/material-requests`) return reply(pageOf([request(0, 'PENDING_APPROVAL'), request(1, 'APPROVED'), request(2, 'MODIFICATION_REQUESTED')]))
    if (path === `/projects/${projectId}/rfqs`) return reply({ ...pageOf([rfq(0), rfq(1, { status: 'DRAFT' })]), canCreate: true })
    const detail = rfqIds.findIndex(id => path === '/rfqs/' + id)
    if (detail >= 0) return reply(rfq(detail), 200, { ETag: `"rfq-v1.${String(detail).padStart(64, '0')}"` })
    return false
  }
  return state
}

async function expectFitsAndMirrors(page, language) {
  await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
  expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(0)
}
const loaded = locator => expect.poll(() => locator.evaluate(image => image.complete && image.naturalWidth > 0)).toBe(true)
// Full-page captures briefly resize the emulated viewport; disabling animations keeps the shell from capturing mid-transition.
const capture = async (page, name) => { if (shots) await page.screenshot({ path: `${shots}/${name}.png`, fullPage: true, animations: 'disabled' }) }

for (const language of languages) {
  test(`01 Premium Login renders the design in ${language}`, async ({ page }) => {
    const errors = []
    page.on('pageerror', error => errors.push(error.message))
    page.on('console', message => { if (message.type() === 'error' && !/status of 401/.test(message.text())) errors.push(message.text()) })
    await page.setViewportSize(desktop)
    await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
    await projectsFixture(page, { signedIn: false })
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'سجّل الدخول إلى مساحة عملك' : 'Sign in to your workspace')
    const photo = page.locator('.auth-brand-panel__photo')
    await loaded(photo)
    expect(await photo.evaluate(image => image.currentSrc)).toMatch(/\/images\/architectural\/login-tower-(640|896)\.webp$/)
    await expect(photo).toHaveCSS('opacity', '0.35')
    await expect(page.locator('.auth-lifecycle__steps li')).toHaveCount(3)
    // Design typefaces are self-hosted and actually used.
    expect(await page.evaluate(async () => { await document.fonts.ready; return ['600 44px "Radio Canada Big"', '400 15px Manrope'].every(font => document.fonts.check(font)) })).toBe(true)
    const brand = await page.locator('.auth-brand-panel').boundingBox(); const form = await page.locator('.auth-panel').boundingBox()
    // The brand panel takes 7 of 12 columns on the reading-start side.
    expect(Math.round(brand.width / desktop.width * 12)).toBe(7)
    expect(language === 'ar' ? brand.x > form.x : brand.x < form.x).toBe(true)
    await expectFitsAndMirrors(page, language)
    await capture(page, `01-login-${language}`)
    expect(errors).toEqual([])
  })

  test(`02 Executive Dashboard is the default Manager presentation in ${language}`, async ({ page }) => {
    await page.setViewportSize(desktop)
    await workspace(page, ['MANAGER'], { language })
    await page.goto('/dashboard')
    const hero = page.locator('.dashboard-hero')
    await expect(hero.getByRole('heading', { level: 1 })).toContainText(language === 'ar' ? /(صباح|مساء) الخير/ : /^Good (morning|afternoon|evening), Synthetic$/)
    await expect(hero.locator('.dashboard-hero-metric dd')).toHaveText([/^4\b/, /^3\b/, /^12\b/, /^5\b/])
    await expect(hero.locator('.dashboard-stage dd')).toHaveText(['9', '12', '5', '3'])
    const attention = page.getByRole('region', { name: language === 'ar' ? 'يتطلب انتباهك' : 'Requires Your Attention' })
    await expect(attention.getByRole('link')).toHaveCount(3)
    await expect(attention.getByRole('link').first()).toHaveAttribute('href', '/material-requests/' + requestIds[0])
    await expect(page.locator('.dashboard-taskbar .dashboard-tasks__segment')).toHaveCount(3)
    await expect(page.locator('.dashboard-rows--projects li')).toHaveCount(3)
    await expect(page.locator('.topbar__dot')).toHaveCount(1)
    await expect(page.locator('.sidebar .nav-link--active .bp-symbol')).toHaveCSS('color', 'rgb(230, 174, 85)')
    await expectFitsAndMirrors(page, language)
    await capture(page, `02-executive-dashboard-${language}`)
  })

  test(`03 Projects Portfolio gallery, list and create dialog in ${language}`, async ({ page }) => {
    await page.setViewportSize(desktop)
    const state = await workspace(page, ['MANAGER'], { language })
    await page.goto('/projects')
    await expect(page.locator('.portfolio-featured')).toHaveCount(1)
    await expect(page.locator('.portfolio-card')).toHaveCount(3)
    for (const cover of await page.locator('.portfolio-cover').all()) {
      await loaded(cover)
      await expect(cover).toHaveAttribute('alt', '')
      expect(await cover.evaluate(image => image.currentSrc)).toMatch(/\/images\/architectural\/project-[a-z-]+-(640|1280)\.webp$/)
    }
    await expectFitsAndMirrors(page, language)
    await capture(page, `03-projects-portfolio-${language}`)
    await page.locator('.portfolio-views button').nth(1).click()
    await expect(page.getByRole('table')).toBeVisible()
    await expect(page.getByRole('table').locator('tbody tr')).toHaveCount(4)
    await page.locator('.bp-topbar-action').click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    await expect(dialog.getByRole('textbox')).toBeFocused()
    await capture(page, `03-projects-create-dialog-${language}`)
    await page.keyboard.press('Escape')
    await expect(dialog).toHaveCount(0)
    expect(state.calls.filter(call => call.method === 'POST')).toEqual([])
  })

  test(`04 Project Details workspace uses scoped previews in ${language}`, async ({ page }) => {
    await page.setViewportSize(desktop)
    await workspace(page, ['MANAGER'], { language })
    await page.goto('/projects/' + projectId)
    const hero = page.locator('.pw-hero')
    await expect(hero.getByRole('heading', { level: 1 })).toHaveText('Synthetic Harbor Project')
    await expect(hero.locator('.pw-hero__summary dd')).toHaveText(['2', '3', '2'])
    const tabs = page.getByRole('navigation', { name: language === 'ar' ? 'أقسام مساحة عمل المشروع' : 'Project workspace areas' })
    // Overview, Tasks, Material Requests, RFQs, Approval Center and the Team Directory.
    await expect(tabs.getByRole('link')).toHaveCount(6)
    await expect(tabs.locator('[aria-current="page"]')).toHaveCount(1)
    await expect(page.locator('.pw-rows').first().locator('li')).toHaveCount(3)
    await expect(page.locator('.pw-row__action--primary')).toHaveAttribute('href', '/material-requests/' + requestIds[0])
    await expect(page.locator('.pw-task-cards li')).toHaveCount(2)
    await expect(page.locator('.pw-team li')).toHaveCount(1)
    await expect(page.locator('.bp-topbar-action')).toHaveAttribute('href', '/messages/new/PROJECT/' + projectId)
    await expectFitsAndMirrors(page, language)
    await capture(page, `04-project-details-${language}`)
  })

  test(`Exploration A and C are alternative Manager presentations in ${language}`, async ({ page }) => {
    await page.setViewportSize(desktop)
    await workspace(page, ['MANAGER'], { language })
    await page.goto('/dashboard')
    const layouts = page.getByRole('group', { name: language === 'ar' ? 'تخطيط لوحة المعلومات' : 'Dashboard layout' })
    await expect(layouts.getByRole('button').first()).toHaveAttribute('aria-pressed', 'true')
    await layouts.getByRole('button').nth(1).click()
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'القيادة التشغيلية' : 'Operational Command')
    await expect(page.locator('.dashboard-tower .dashboard-tile')).toHaveCount(4)
    await loaded(page.locator('.dashboard-featured img'))
    await expectFitsAndMirrors(page, language)
    await capture(page, `05-exploration-a-command-center-${language}`)
    await layouts.getByRole('button').nth(2).click()
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'مشاريع البناء النشطة' : 'Active Construction Projects')
    await expect(page.locator('.dashboard-project-grid .dashboard-project')).toHaveCount(3)
    for (const image of await page.locator('.dashboard-project img').all()) await loaded(image)
    await expect(page.locator('.dashboard-band dd')).toHaveText(['12', '5', '3'])
    await expectFitsAndMirrors(page, language)
    await capture(page, `07-exploration-c-site-first-${language}`)
    // The choice lasts for the session in memory; a reload returns to the default Executive Dashboard.
    await page.reload()
    await expect(page.locator('.dashboard-hero-metric')).toHaveCount(4)
  })

  test(`Exploration B is the Procurement Officer matrix with an RFQ inspector in ${language}`, async ({ page }) => {
    await page.setViewportSize(desktop)
    // Procurement-Officer-only sessions open the PO-01 Procurement Dashboard (procurement-workspace.spec.js); the shared
    // Procurement Matrix still serves Procurement Officers who hold another business role.
    await workspace(page, ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'], { language })
    await page.goto('/dashboard')
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'مصفوفة المشتريات' : 'Procurement Matrix')
    await expect(page.locator('.dashboard-matrix-metrics dd')).toHaveText([/^9\b/, /^4\b/, /^12\b/, /^18\b/, /^7\b/, /^5\b/])
    const rows = page.locator('.dashboard-rfq')
    await expect(rows).toHaveCount(3)
    await expect(rows.nth(1)).toContainText('EUR')
    await expect(rows.first()).toHaveAttribute('aria-pressed', 'true')
    await rows.nth(1).click()
    await expect(rows.nth(1)).toHaveAttribute('aria-pressed', 'true')
    const inspector = page.locator('.dashboard-inspector')
    await expect(inspector.getByRole('heading', { level: 2 })).toHaveText('Synthetic Glazing Units')
    await expect(inspector.locator('.dashboard-inspector__facts dd').first()).toHaveText('EUR')
    await expect(inspector.getByRole('link').nth(1)).toHaveAttribute('href', `/rfqs/${rfqIds[1]}/quotation-comparison`)
    await expectFitsAndMirrors(page, language)
    await capture(page, `06-exploration-b-procurement-matrix-${language}`)
  })
}

test('the navigation rail opens at 72px, expands to 240px and mirrors in Arabic', async ({ page }) => {
  await page.setViewportSize(desktop)
  await workspace(page, ['MANAGER'])
  await page.goto('/projects')
  const sidebar = page.locator('#primary-sidebar')
  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(72)
  await page.getByRole('button', { name: 'Expand navigation sidebar' }).click()
  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(240)
  await expect(page.locator('.sidebar__name')).toBeVisible()
  await switchTo(page, 'العربية').click()
  await expect.poll(async () => { const box = await sidebar.boundingBox(); return Math.round(box.x + box.width) }).toBe(desktop.width)
})

test('mobile layouts keep the designs usable in both languages', async ({ page }) => {
  await page.setViewportSize(mobile)
  await workspace(page, ['MANAGER'])
  for (const [path, name] of [['/dashboard', 'dashboard'], ['/projects', 'portfolio'], ['/projects/' + projectId, 'project']]) {
    for (const language of languages) {
      await page.goto(path)
      await switchTo(page, language === 'ar' ? 'العربية' : 'English').click()
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
      await expectFitsAndMirrors(page, language)
      await capture(page, `mobile-${name}-${language}`)
    }
  }
})
