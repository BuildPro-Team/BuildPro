import { expect, test } from '@playwright/test'
import { dashboardViews } from '../src/features/dashboard/dashboardApi.js'
import { fixtureId, projectsFixture } from './project-fixture.js'

test('compact navigation keeps keyboard focus in the scrollable drawer and restores it on close', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 300 })
  await projectsFixture(page, { roles: ['MANAGER', 'PROCUREMENT_OFFICER'] })
  await page.goto('/')
  const menu = page.getByRole('button', { name: 'Toggle navigation' })
  await menu.focus()
  await page.keyboard.press('Enter')

  const drawer = page.getByRole('dialog', { name: 'Workspace navigation' })
  const close = drawer.getByRole('button', { name: 'Close navigation' })
  await expect(drawer).toHaveAttribute('aria-modal', 'true')
  await expect(close).toBeFocused()
  await expect(page.locator('.shell-content')).toHaveAttribute('inert', '')
  await menu.evaluate(button => button.focus())
  await expect(close).toBeFocused()
  await page.keyboard.press('Shift+Tab')
  await expect(drawer.getByRole('link', { name: 'Messages' })).toBeFocused()
  expect(await drawer.evaluate(element => element.scrollTop)).toBeGreaterThan(0)
  await page.keyboard.press('Tab')
  await expect(close).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(menu).toBeFocused()
  await expect(menu).toHaveAttribute('aria-expanded', 'false')
  await expect(page.getByRole('main')).toBeVisible()
})

test('dashboard uses current role, clears data on role change and opens the scoped record route', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const state = await projectsFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER'] })
  const id = fixtureId(950)
  let engineerDenied = true
  let completeManagerLoad
  const managerLoad = new Promise(resolve => { completeManagerLoad = resolve })
  state.before = async ({ url, method, json, error }) => {
    if (url.pathname !== '/api/v1/dashboard') return false
    expect(method).toBe('GET')
    const role = url.searchParams.get('role')
    if (role === 'MANAGER') await managerLoad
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
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByLabel('Dashboard view')).toHaveValue('MANAGER')
  await expect(page.getByText('Manager Workspace · Operational Overview', { exact: true })).toBeVisible()
  await expect(page.getByRole('status')).toContainText('Loading dashboard')
  await expect(page.getByRole('button', { name: 'Refresh dashboard' })).toBeDisabled()
  completeManagerLoad()
  await expect(page.getByRole('link', { name: 'Review Assigned project request' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await page.getByLabel('Dashboard view').selectOption('SITE_ENGINEER')
  await expect(page.getByRole('alert')).toContainText('unavailable to your account')
  await expect(page.getByText('Pending approvals', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Review Assigned project request' })).toHaveCount(0)
  engineerDenied = false
  await page.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(page.getByText('No activity in this view yet.')).toBeVisible()

  await page.getByLabel('Dashboard view').selectOption('MANAGER')
  await page.getByRole('link', { name: 'Review Assigned project request' }).click()
  await expect(page).toHaveURL(new RegExp('/material-requests/' + id + '$'))
})

test('task status distribution counts overdue tasks only in their lifecycle states', async ({ page }) => {
  const role = 'MANAGER'
  const state = await projectsFixture(page, { roles: [role] })
  state.before = async ({ url, json }) => {
    if (url.pathname !== '/api/v1/dashboard') return false
    const counts = Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 0]))
    Object.assign(counts, { tasksNotStarted: 4, tasksInProgress: 3, tasksCompleted: 2, overdueTasks: 3 })
    await json({ role, counts, preview: [] })
    return true
  }

  await page.goto('/dashboard')
  const distribution = page.getByRole('region', { name: 'Task Operations' })
  await expect(distribution.getByText('9 total tasks')).toBeVisible()
  await expect(distribution.getByRole('img', {
    name: 'Task counts: 4 tasks not started, 3 tasks in progress, 2 completed tasks', exact: true,
  })).toBeVisible()
  await expect(distribution.locator('.dashboard-tasks__segment')).toHaveCount(3)
  await expect(distribution.getByText('3 Overdue Tasks', { exact: true })).toBeVisible()
  await expect(distribution.getByRole('img', { name: /Overdue/i })).toHaveCount(0)
})

test('dashboard totals and procurement stages stay readable in both System themes', async ({ page }) => {
  const role = 'MANAGER'
  const state = await projectsFixture(page, { roles: [role] })
  state.before = async ({ url, json }) => {
    if (url.pathname !== '/api/v1/dashboard') return false
    const counts = Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 0]))
    await json({ role, counts: { ...counts, activeProjects: 2, openRfqs: 3 }, preview: [] })
    return true
  }

  await page.addInitScript(() => localStorage.setItem('buildpro.theme', 'system'))
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.goto('/dashboard')

  const hero = page.getByRole('region', { name: /^Good / })
  const total = hero.locator('.dashboard-hero-metric > dt').filter({ hasText: /^Active projects$/ }).locator('..')
  const stage = hero.locator('.dashboard-stage > dt').filter({ hasText: /^Open RFQs$/ }).locator('..')
  await expect(hero).toHaveCSS('background-color', 'rgb(17, 27, 42)')
  await expect(total).toHaveCSS('background-color', 'rgb(36, 53, 75)')
  await expect(stage).toHaveCSS('background-color', 'rgb(36, 53, 75)')
  await expect(total.locator('dd')).toHaveCSS('color', 'rgb(255, 255, 255)')
  await expect(stage.locator('dd')).toHaveCSS('color', 'rgb(255, 255, 255)')

  await page.emulateMedia({ colorScheme: 'light' })
  await expect(hero).toHaveCSS('background-color', 'rgb(20, 34, 56)')
  await expect(total).toHaveCSS('background-color', 'rgb(35, 49, 71)')
  await expect(stage).toHaveCSS('background-color', 'rgb(35, 49, 71)')
  await expect(total.locator('dd')).toHaveCSS('color', 'rgb(255, 255, 255)')
  await expect(stage.locator('dd')).toHaveCSS('color', 'rgb(255, 255, 255)')
})
