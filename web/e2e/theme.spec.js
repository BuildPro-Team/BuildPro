import { expect, test } from '@playwright/test'
import { projectsFixture } from './project-fixture.js'

const canvas = { light: 'rgb(245, 247, 250)', dark: 'rgb(16, 26, 41)' }

test('theme defaults to Light and the native selector applies and remembers keyboard choices', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.goto('/')
  const theme = page.getByRole('combobox', { name: 'Theme' })
  const body = page.locator('body')
  await expect(theme).toHaveValue('light')
  await expect(body).toHaveCSS('background-color', canvas.light)
  const email = page.locator('#login-email')
  await email.fill('fixture@example.test')

  await page.getByRole('button', { name: 'English' }).focus()
  await page.keyboard.press('Shift+Tab')
  await expect(theme).toBeFocused()
  await expect(theme).toHaveCSS('outline-style', 'solid')
  await expect(theme).toHaveCSS('outline-width', '3px')
  await page.keyboard.press('ArrowDown')
  await expect(theme).toHaveValue('dark')
  await expect(body).toHaveCSS('background-color', canvas.dark)
  await expect(email).toHaveValue('fixture@example.test')
  await page.emulateMedia({ colorScheme: 'light' })
  await page.reload()
  await expect(theme).toHaveValue('dark')
  await expect(body).toHaveCSS('background-color', canvas.dark)

  await theme.press('ArrowUp')
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.reload()
  await expect(theme).toHaveValue('light')
  await expect(body).toHaveCSS('background-color', canvas.light)
  expect(await page.evaluate(() => localStorage.getItem('buildpro.theme'))).toBe('light')
})

test('System persists and follows appearance changes in the Arabic Project shell', async ({ page }) => {
  await projectsFixture(page)
  await page.setViewportSize({ width: 320, height: 740 })
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.goto('/projects')
  await page.getByRole('combobox', { name: 'Theme' }).selectOption('system')
  await page.getByRole('button', { name: 'العربية' }).click()

  const theme = page.getByRole('combobox', { name: 'المظهر' })
  await expect(theme.locator('option:checked')).toHaveText('النظام')
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(page.locator('body')).toHaveCSS('background-color', canvas.dark)
  await expect(page.locator('.topbar')).toHaveCSS('background-color', 'rgb(24, 37, 55)')
  await expect(page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true })).toBeVisible()
  expect(await page.locator('html').evaluate(element => element.scrollWidth)).toBeLessThanOrEqual(320)

  await page.emulateMedia({ colorScheme: 'light' })
  await expect(page.locator('body')).toHaveCSS('background-color', canvas.light)
  await page.reload()
  await expect(theme).toHaveValue('system')
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await page.emulateMedia({ colorScheme: 'dark' })
  await expect(page.locator('body')).toHaveCSS('background-color', canvas.dark)
})

test('a saved Dark preference colors the initial page before the application loads', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  await page.addInitScript(() => localStorage.setItem('buildpro.theme', 'dark'))
  await page.route('**/assets/*.js', route => route.abort())
  await page.goto('/')
  await expect(page.locator('#root')).toBeEmpty()
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark')
  await expect(page.locator('html')).toHaveCSS('background-color', canvas.dark)
})
