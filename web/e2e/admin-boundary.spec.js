// Security regression for the System Administrator workspace. Only an organization-less SYSTEM_ADMINISTRATOR session
// gets the Admin interface (and the server authorizes every Admin read independently, see admin-integration.spec.js).
// Business sessions, including any organization account that carries the System Administrator role, never see Admin
// screens or navigation and never call the Admin API. The dev-only design preview is not served by the production build.
import { test, expect } from '@playwright/test'
import { projectsFixture } from './project-fixture.js'

const adminPaths = ['/admin', '/admin/users', '/admin/organizations', '/admin/roles', '/admin/monitoring', '/admin/settings', '/users', '/organizations', '/system-settings']

for (const roles of [['MANAGER'], ['SITE_ENGINEER'], ['PROCUREMENT_OFFICER'], ['SUPPLIER'], ['SYSTEM_ADMINISTRATOR'], ['MANAGER', 'SYSTEM_ADMINISTRATOR']]) {
  test(`${roles.join('+')} on an organization account cannot reach an Admin workspace or Admin navigation`, async ({ page }) => {
    const state = await projectsFixture(page, { roles })
    for (const path of adminPaths) {
      await page.goto(path)
      await expect(page.getByRole('heading', { level: 1, name: 'Page unavailable' })).toBeVisible()
      await expect(page.getByText(/User Management|Organization Management|Roles & Permissions|System Monitoring|Admin Design Preview/)).toHaveCount(0)
    }
    await page.goto('/')
    await expect(page).toHaveURL('/')
    await expect(page.getByRole('navigation', { name: 'Primary navigation' }).getByRole('link', { name: /Admin|Users|Organizations|Monitoring|Settings/ })).toHaveCount(0)
    expect(state.calls.filter(call => /\/api\/v1\/(admin|users|organizations|roles|telemetry|logs)/.test(call.path))).toEqual([])
  })
}

test('the production build does not serve the Admin design preview or its fixtures', async ({ page }) => {
  await projectsFixture(page, { roles: ['MANAGER'] })
  const response = await page.goto('/admin-preview.html')
  const body = await response.text()
  expect(body).not.toContain('admin-preview/main.jsx')
  expect(body).not.toContain('Admin Design Preview')
  await expect(page.getByText(/Admin Design Preview|Illustrative Data|Sample Northline/)).toHaveCount(0)
})
