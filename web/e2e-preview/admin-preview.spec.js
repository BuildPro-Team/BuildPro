// Admin Design Preview (dev-only, synthetic fixtures). Verifies the eight screens, filters, invalid identifiers,
// unavailable mutations, telemetry/empty states, fallbacks, keyboard use, RTL and that no backend request is made.
import { test, expect } from '@playwright/test'

const id = n => `0d1a7e5c-0000-4000-8000-${String(n).padStart(12, '0')}`
const screens = [['dashboard', 'Welcome, Sample Platform Admin'], ['users', 'User Management'], [`users/${id(3)}`, 'Sample Omar Engineer'],
  ['organizations', 'Organization Management'], [`organizations/${id(101)}`, 'Sample Northline Structural'], ['roles', 'Roles & Permissions'],
  ['monitoring', 'System Monitoring & Logs'], ['settings', 'System Settings']]
const viewports = { desktop: { width: 1440, height: 900 }, mobile: { width: 390, height: 844 } }
const shots = process.env.ADMIN_SHOTS

function watchRequests(page) {
  const offending = []
  page.on('request', request => { const url = new URL(request.url()); if (url.host !== '127.0.0.1:5196' || url.pathname.startsWith('/api/')) offending.push(request.url()) })
  return offending
}
const open = async (page, path) => { await page.goto(`/admin-preview.html#/${path}`); await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1) }
const overflow = page => page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)

for (const [size, viewport] of Object.entries(viewports)) {
  for (const language of ['en', 'ar']) {
    test(`all eight Admin preview screens render in ${language} at ${size} without backend requests`, async ({ page }) => {
      const offending = watchRequests(page); const errors = []; page.on('pageerror', error => errors.push(error.message))
      await page.setViewportSize(viewport)
      await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
      for (const [path, heading] of screens) {
        await open(page, path)
        await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
        await expect(page.locator('.ad-preview__label')).toBeVisible()
        if (language === 'en' || heading.startsWith('Sample')) await expect(page.getByRole('heading', { level: 1 })).toContainText(heading.replace('Welcome, ', language === 'en' ? 'Welcome, ' : ''))
        expect(await overflow(page)).toBeLessThanOrEqual(0)
        if (shots) await page.screenshot({ path: `${shots}/${size}-${language}-${path.replace(/[/]/g, '_')}.png`, fullPage: true, animations: 'disabled' })
      }
      expect(offending).toEqual([]); expect(errors).toEqual([])
    })
  }
}

test('user directory filters by status, search, organization and role, paginates and opens the inspector', async ({ page }) => {
  await open(page, 'users')
  const rows = page.getByRole('table').locator('tbody tr')
  await expect(rows).toHaveCount(13)
  await expect(page.getByText('Showing 1–13 of 13')).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'User pagination' })).toHaveCount(0)
  await page.getByRole('group', { name: 'Account status filter' }).getByRole('button', { name: /Suspended/ }).click()
  await expect(rows).toHaveCount(1)
  await page.getByRole('group', { name: 'Account status filter' }).getByRole('button', { name: /All users/ }).click()
  await page.getByLabel('Organization', { exact: true }).selectOption('PLATFORM')
  await expect(rows).toHaveCount(1)
  await page.getByLabel('Organization', { exact: true }).selectOption('ALL')
  await page.getByLabel('Role', { exact: true }).selectOption('SUPPLIER')
  await expect(rows).toHaveCount(3)
  await page.getByLabel('Role', { exact: true }).selectOption('ALL')
  await page.getByLabel('Search full name or email').fill('harborview')
  await expect(rows).toHaveCount(4)
  await page.getByRole('button', { name: 'Inspect Sample Hala Manager' }).click()
  const inspector = page.getByRole('complementary', { name: 'Identity inspector' })
  await expect(inspector).toContainText('hala@harborview.example.test')
  await inspector.getByRole('link', { name: 'Open full profile' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Sample Hala Manager')
})

test('invalid identifiers show explicit not-found states instead of another record', async ({ page }) => {
  await page.goto('/admin-preview.html#/users/not-a-real-user')
  await expect(page.getByText('Account not found').first()).toBeVisible()
  await expect(page.getByText('Sample Platform Admin')).toHaveCount(0)
  await page.goto('/admin-preview.html#/organizations/unknown')
  await expect(page.getByText('Organization not found').first()).toBeVisible()
})

test('role eligibility, lifecycle safeguards and every Admin mutation are presented as unavailable', async ({ page }) => {
  const offending = watchRequests(page)
  await open(page, `users/${id(9)}`)
  await expect(page.locator('.ad-role-card', { hasText: 'Manager' })).toContainText('Not eligible for this account type')
  await page.getByRole('button', { name: 'Manage roles' }).click()
  const drawer = page.getByRole('dialog', { name: 'Manage role assignments' })
  await expect(drawer.getByText('Backend integration required')).toBeVisible()
  await expect(drawer.getByRole('button', { name: 'Update roles' })).toBeDisabled()
  for (const box of await drawer.getByRole('checkbox').all()) await expect(box).toBeDisabled()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button', { name: 'Manage roles' })).toBeFocused()
  await page.getByRole('button', { name: 'Suspend account' }).click()
  await expect(page.getByRole('dialog', { name: 'Confirm account status change' }).getByRole('button', { name: 'Change status' })).toBeDisabled()
  await page.keyboard.press('Escape')
  await open(page, `users/${id(1)}`)
  await expect(page.getByText(/self-lockout prevention/)).toBeVisible()
  await expect(page.getByText(/last active System Administrator/)).toBeVisible()
  await open(page, 'users')
  await page.getByRole('button', { name: 'Provision User' }).click()
  const provision = page.getByRole('dialog', { name: 'Create platform user' })
  await expect(provision.getByRole('button', { name: 'Provision user' })).toBeDisabled()
  await expect(provision.getByText(/No password, token or invitation is generated/)).toBeVisible()
  await page.keyboard.press('Escape')
  await open(page, 'organizations')
  await page.getByRole('button', { name: 'Create Organization' }).click()
  await expect(page.getByRole('dialog', { name: 'Create Organization' }).getByRole('button', { name: 'Create Organization' })).toBeDisabled()
  await page.keyboard.press('Escape')
  await open(page, `organizations/${id(101)}`)
  await page.getByRole('button', { name: 'Deactivate organization' }).click()
  await expect(page.getByRole('dialog', { name: 'Change organization status?' }).getByRole('button', { name: 'Change status' })).toBeDisabled()
  expect(offending).toEqual([])
})

test('empty and unavailable directories show zero counts and error states, never invented figures', async ({ page }) => {
  await open(page, 'dashboard')
  await page.getByLabel('Preview data').selectOption('empty')
  const metrics = page.getByRole('definition')
  await expect(page.locator('.ad-metrics')).toContainText('0')
  await expect(page.locator('.ad-metrics')).toContainText('—')
  await expect(page.locator('.ad-metrics')).not.toContainText('%')
  await page.getByLabel('Preview data').selectOption('unavailable')
  await expect(page.getByRole('alert')).toContainText('The administration service is temporarily unavailable. Try again.')
  await expect(metrics).toHaveCount(0)
  await page.goto('/admin-preview.html#/monitoring')
  await page.getByLabel('Preview data').selectOption('unavailable')
  await expect(page.getByRole('heading', { name: 'Telemetry not configured' })).toBeVisible()
  await expect(page.locator('.ad-metrics')).toContainText('Not configured')
  await expect(page.getByRole('table')).toHaveCount(0)
})

test('monitoring filters by severity and redacts secrets in sanitized event details', async ({ page }) => {
  await open(page, 'monitoring')
  await page.getByRole('group', { name: 'Filter by severity' }).getByRole('button', { name: /ERROR/ }).click()
  const rows = page.getByRole('table').locator('tbody tr'); await expect(rows).toHaveCount(1)
  await expect(page.getByText('abc123')).toHaveCount(0)
  await rows.getByRole('button').click()
  const drawer = page.getByRole('dialog', { name: 'Sanitized event details' })
  await expect(drawer).toContainText('token=[redacted]')
  await expect(drawer).not.toContainText('abc123')
})

test('roles explorer is read-only and separates verified policies from proposed Admin capabilities', async ({ page }) => {
  await open(page, 'roles')
  await page.getByRole('group', { name: 'Choose a role' }).getByRole('button', { name: /System Administrator/ }).click()
  await expect(page.getByRole('region', { name: /System Administrator/ })).toContainText('Verified')
  await expect(page.getByRole('table').locator('tbody tr').filter({ hasText: 'Read the user and organization directory' })).toContainText('Verified')
  await expect(page.getByRole('table').locator('tbody tr').filter({ hasText: 'Manage user accounts' })).toContainText('Proposed')
  await expect(page.getByRole('table').locator('tbody tr').filter({ hasText: 'Issue purchase orders' })).toContainText('Verified')
  await expect(page.getByRole('checkbox')).toHaveCount(0)
  await expect(page.getByRole('switch')).toHaveCount(0)
})

test('keyboard navigation reaches workspaces and settings sections', async ({ page }) => {
  await open(page, 'dashboard')
  await page.getByRole('link', { name: /Organization Governance/ }).focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { level: 1, name: 'Organization Management' })).toBeFocused()
  await open(page, 'settings')
  await page.getByRole('navigation', { name: 'Settings sections' }).getByRole('link', { name: /D · Configuration readiness/ }).click()
  await expect(page.locator('#settings-readiness')).toBeFocused()
  await expect(page.getByRole('button', { name: /Save/ })).toHaveCount(0)
})

test('organization imagery differs by type and falls back to plates when images fail', async ({ page }) => {
  await open(page, 'organizations')
  const sources = await page.locator('.ad-org img').evaluateAll(images => images.map(image => image.getAttribute('src')))
  expect(new Set(sources).size).toBeGreaterThan(2)
  await page.route('**/images/**', route => route.abort())
  await page.reload()
  await expect(page.locator('.ad-org .sw-plate')).toHaveCount(5)
  expect(await overflow(page)).toBeLessThanOrEqual(0)
})
