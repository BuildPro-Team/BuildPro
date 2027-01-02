import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const canvas = { light: 'rgb(244, 245, 242)', dark: 'rgb(17, 27, 24)' }

test('theme defaults to Light, persists, follows System and preserves the RTL sign-in form', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  await page.setViewportSize({ width: 320, height: 740 })
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.goto('/')
  const body = page.locator('body')
  const selector = page.getByRole('combobox', { name: 'Theme' })
  await expect(selector).toHaveValue('light')
  await expect(body).toHaveCSS('background-color', canvas.light)
  await page.locator('#login-email').fill('fixture@example.test')
  await selector.selectOption('dark')
  await expect(body).toHaveCSS('background-color', canvas.dark)
  await expect(page.locator('#login-email')).toHaveValue('fixture@example.test')
  await page.getByRole('button', { name: 'العربية' }).click()
  await page.reload()
  const translated = page.getByRole('combobox', { name: 'المظهر' })
  await expect(translated).toHaveValue('dark')
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(body).toHaveCSS('background-color', canvas.dark)
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320)

  await translated.selectOption('system')
  await page.emulateMedia({ colorScheme: 'light' })
  await expect(body).toHaveCSS('background-color', canvas.light)
  await page.emulateMedia({ colorScheme: 'dark' })
  await expect(body).toHaveCSS('background-color', canvas.dark)
  await page.emulateMedia({ media: 'print', colorScheme: 'dark' })
  await expect(body).toHaveCSS('background-color', canvas.light)
})

for (const role of ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']) {
  test(`${role} inherits the theme in the signed-in workspace`, async ({ page }) => {
    const state = await projectsFixture(page, { roles: [role] })
    await page.goto('/')
    await page.getByRole('combobox', { name: 'Theme' }).selectOption('dark')
    await expect(page.locator('body')).toHaveCSS('background-color', canvas.dark)
    await expect(page.getByRole('navigation', { name: 'Primary navigation' })).toBeVisible()
    expect(state.calls.some(call => /\/auth\/(login|logout)$/.test(call.path))).toBe(false)
  })
}

test('the unread notification highlight adapts to Dark without losing its status', async ({ page }) => {
  const state = await projectsFixture(page)
  state.before = async ({ url, json }) => {
    if (url.pathname === '/api/v1/notifications/unread-count') {
      await json({ count: 1 })
    } else if (url.pathname === '/api/v1/notifications') {
      await json({ data: [{ notificationId: fixtureId(90), notificationType: 'QuotationSubmitted',
        content: 'A supplier submitted a quotation.', isRead: false, createdAt: '2026-12-01T08:00:00Z' }], nextCursor: null })
    } else return false
    return true
  }
  await page.goto('/notifications')
  const unread = page.locator('.aw-stream__item--unread')
  await expect(unread).toHaveCSS('background-color', 'rgb(255, 253, 248)')
  await page.getByRole('combobox', { name: 'Theme' }).selectOption('dark')
  await expect(unread).toHaveCSS('background-color', 'rgb(48, 41, 31)')
  await expect(unread).toContainText('A supplier submitted a quotation.')
})
