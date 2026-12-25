import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const viewports = { desktop: { width: 1440, height: 900 }, tablet: { width: 768, height: 1024 }, mobile: { width: 390, height: 844 } }
const roles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER', 'SUPPLIER']
const shotDirectory = process.env.BUILDPRO_I18N_SCREENSHOTS
const primary = page => page.getByRole('navigation', { name: /Primary navigation|التنقل الرئيسي/ })
const menu = page => page.getByRole('button', { name: /Toggle navigation|تبديل التنقل/ })
const switchTo = (page, name) => page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name })

async function expectNoHorizontalOverflow(page) {
  const overflow = await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)
  expect(overflow).toBeLessThanOrEqual(0)
}

test('English is the default; Arabic switches lang/dir, persists across reloads and can be reverted', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  await page.goto('/')
  await expect(page.locator('html')).toHaveAttribute('lang', 'en')
  await expect(page.locator('html')).toHaveAttribute('dir', 'ltr')
  await expect(switchTo(page, 'English')).toHaveAttribute('aria-pressed', 'true')

  await switchTo(page, 'العربية').click()
  await expect(page.locator('html')).toHaveAttribute('lang', 'ar')
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(page.getByRole('heading', { level: 1, name: 'تسجيل الدخول إلى BuildPro' })).toBeVisible()
  await expect(page.getByLabel('البريد الإلكتروني')).toHaveCSS('direction', 'ltr')

  await page.setViewportSize(viewports.mobile)
  await page.reload()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  const submit = page.getByRole('button', { name: 'تسجيل الدخول', exact: true })
  await expect(submit).toBeVisible()
  const box = await submit.boundingBox()
  expect(box.y + box.height).toBeLessThanOrEqual(viewports.mobile.height)
  await expectNoHorizontalOverflow(page)
  if (shotDirectory) await page.screenshot({ path: `${shotDirectory}/login-mobile-ar.png` })

  await switchTo(page, 'English').click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'ltr')
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible()
})

test('Arabic validation messages are translated', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  await page.goto('/')
  await switchTo(page, 'العربية').click()
  await page.getByRole('button', { name: 'تسجيل الدخول', exact: true }).click()
  await expect(page.locator('#email-error')).not.toHaveText(/[A-Za-z]{3}/)
})

test('switching language keeps the session, route and unsaved input', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['MANAGER'] })
  await page.goto('/projects')
  const search = page.getByRole('searchbox').first()
  await search.fill('Harbor')
  const logins = state.calls.filter(call => call.path.endsWith('/auth/login')).length
  await switchTo(page, 'العربية').click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(page).toHaveURL(/\/projects$/)
  await expect(page.getByRole('searchbox').first()).toHaveValue('Harbor')
  await expect(page.getByRole('heading', { level: 1, name: 'المشاريع' })).toBeVisible()
  expect(state.calls.filter(call => call.path.endsWith('/auth/login')).length).toBe(logins)
  expect(state.calls.some(call => call.path.endsWith('/auth/logout'))).toBe(false)
})

test('Arabic keeps project, task and RFQ titles as stored text', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER'] })
  const projectId = fixtureId(1)
  const rfqId = fixtureId(201)
  const tasks = ['Projects', '__proto__'].map((title, index) => ({
    title, taskId: fixtureId(230 + index), projectId, status: 'NOT_STARTED', dueDate: null,
    assignedToUserId: null, assigneeName: null, canManage: false, canOperate: false,
  }))
  const rfq = { rfqId, projectId, title: 'Projects', currencyCode: 'ILS', status: 'ISSUED',
    submissionDeadline: '2027-12-01T00:00:00Z', items: [], sources: [], suppliers: [],
    canEdit: false, canIssue: false, canCancel: false }
  const pageOf = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: 1 } })
  state.projects[0].name = 'Projects'
  state.before = async ({ url, json }) => {
    if (url.pathname === `/api/v1/projects/${projectId}/tasks`) await json({ ...pageOf(tasks), canCreate: false })
    else if (url.pathname === `/api/v1/projects/${projectId}/rfqs`) await json({ ...pageOf([rfq]), canCreate: false })
    else if (url.pathname === `/api/v1/rfqs/${rfqId}`) await json(rfq, 200, { ETag: `"rfq-v1.${'0'.repeat(63)}1"` })
    else return false
    return true
  }

  await page.goto('/projects')
  await switchTo(page, 'العربية').click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(page.getByRole('main').getByRole('link', { name: 'Projects', exact: true })).toBeVisible()

  await page.goto(`/projects/${projectId}/tasks`)
  for (const { title } of tasks) {
    await expect(page.getByRole('main').getByRole('link', { name: title, exact: true })).toBeVisible()
  }

  await page.goto(`/projects/${projectId}/rfqs`)
  await page.getByRole('main').getByRole('link', { name: 'Projects', exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Projects', exact: true })).toBeVisible()
})

test('catalog tab arrow keys follow the reading direction in Arabic', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['MANAGER', 'PROCUREMENT_OFFICER'] })
  state.before = async ({ url, json }) => /\/api\/v1\/(materials|material-categories)$/.test(url.pathname)
    ? (await json({ data: [], page: { number: 1, size: 25, totalItems: 0, totalPages: 0 } }), true) : false
  await page.goto('/catalog')
  await switchTo(page, 'العربية').click()
  const materials = page.getByRole('tab', { name: 'المواد' })
  await materials.focus()
  await page.keyboard.press('ArrowLeft')
  await expect(page.getByRole('tab', { name: 'الفئات' })).toHaveAttribute('aria-selected', 'true')
})

for (const role of roles) {
  for (const [size, viewport] of Object.entries(viewports)) {
    for (const language of ['en', 'ar']) {
      test(`${role} workspace in ${language} at ${size} has no overflow and mirrors correctly`, async ({ page }) => {
        await page.setViewportSize(viewport)
        await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
        const state = await projectsFixture(page, { roles: [role] })
        if (role === 'MANAGER' && language === 'ar') {
          state.before = async ({ url, json }) => {
            if (url.pathname !== '/api/v1/notifications/unread-count') return false
            await json({ count: 3 })
            return true
          }
        }
        const paths = role === 'SUPPLIER' ? ['/', '/supplier/rfqs', '/notifications'] : ['/', '/projects', `/projects/${fixtureId(1)}`, '/notifications']
        for (const path of paths) {
          await page.goto(path)
          await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
          // Access-denied or empty states are valid renders too; they must also be mirrored and fit.
          await expect(page.locator('main').locator('h1, [role="alert"], [role="status"]').first()).toBeVisible()
          await expectNoHorizontalOverflow(page)
          if (shotDirectory) await page.screenshot({ path: `${shotDirectory}/${role}-${size}-${language}${path.replace(/\//g, '_')}.png`, fullPage: true })
        }
        if (role === 'MANAGER' && language === 'ar') {
          await expect(page.getByRole('banner').getByRole('link', { name: 'الإشعارات (\u20683\u2069 غير مقروءة)', exact: true })).toBeVisible()
        }
        if (size === 'mobile' || size === 'tablet') await menu(page).click()
        if (role === 'MANAGER' && language === 'ar') {
          await expect(primary(page).getByText('المشروع الحالي', { exact: true })).toHaveCount(1)
        }
        if (role === 'SUPPLIER' && language === 'ar') {
          await expect(primary(page).getByRole('link', { name: 'قوائم المواد', exact: true })).toBeVisible()
        }
        const labels = await primary(page).locator('.nav-link__label').allTextContents()
        expect(labels.length).toBeGreaterThan(0)
        for (const label of labels) {
          if (language === 'ar') expect(label).not.toMatch(/[A-Za-z]/)
          else expect(label).toMatch(/^[A-Za-z ]+$/)
        }
        if (size === 'desktop') {
          const sidebar = await page.locator('#primary-sidebar').boundingBox()
          const main = await page.locator('main').boundingBox()
          if (language === 'ar') expect(sidebar.x).toBeGreaterThan(main.x)
          else expect(sidebar.x).toBeLessThan(main.x)
        } else {
          await expect(page.getByRole('dialog')).toBeVisible()
          // The drawer slides in from the inline-start edge; wait for its transition to settle.
          const edge = async () => {
            const drawer = await page.locator('#primary-sidebar').boundingBox()
            return Math.round(language === 'ar' ? drawer.x + drawer.width : drawer.x)
          }
          await expect.poll(edge).toBe(language === 'ar' ? viewport.width : 0)
          await expectNoHorizontalOverflow(page)
        }
      })
    }
  }
}
