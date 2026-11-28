import { expect, test } from '@playwright/test'
import { dashboardViews } from '../src/features/dashboard/dashboardApi.js'
import { fixtureId, projectsFixture } from './project-fixture.js'

test('dashboard uses current role, clears data on role change and opens the scoped record route', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const state = await projectsFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER'] })
  const id = fixtureId(950)
  let engineerDenied = true
  state.before = async ({ url, method, json, error }) => {
    if (url.pathname !== '/api/v1/dashboard') return false
    expect(method).toBe('GET')
    const role = url.searchParams.get('role')
    if (role === 'SITE_ENGINEER' && engineerDenied) {
      await error(403, 'ACCESS_DENIED')
      return true
    }
    const counts = Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 0]))
    if (role === 'MANAGER') counts.pendingApprovals = 1
    await json({ role, counts, preview: role === 'MANAGER' ? [{ id, title: 'Assigned project request' }] : [] })
    return true
  }

  await page.goto('/')
  await page.getByRole('button', { name: 'Toggle navigation' }).click()
  await page.getByRole('link', { name: 'Dashboard' }).click()
  await expect(page.getByRole('heading', { name: 'Manager dashboard' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Assigned project request' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await page.getByLabel('Dashboard view').selectOption('SITE_ENGINEER')
  await expect(page.getByRole('alert')).toContainText('unavailable to your account')
  await expect(page.getByText('Pending approvals', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Assigned project request' })).toHaveCount(0)
  engineerDenied = false
  await page.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(page.getByText('No activity in this view yet.')).toBeVisible()

  await page.getByLabel('Dashboard view').selectOption('MANAGER')
  await page.getByRole('link', { name: 'Assigned project request' }).click()
  await expect(page).toHaveURL(new RegExp('/material-requests/' + id + '$'))
})
