import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

test('notification inbox pages, marks read through CSRF and rechecks the destination', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const state = await projectsFixture(page, { roles: ['SITE_ENGINEER'] })
  const id = fixtureId(950)
  const older = fixtureId(951)
  const conversation = fixtureId(952)
  const createdAt = '2026-11-28T14:00:00Z'
  let isRead = false
  let allowed = false
  state.before = async args => (await dispatch(args)) !== false
  function dispatch({ route, url, method, json, error }) {
    const path = url.pathname.slice('/api/v1'.length)
    if (path === '/notifications/unread-count') return json({ count: isRead ? 0 : 1 })
    if (path === '/notifications') return json(url.searchParams.has('cursor')
      ? { data: [{ notificationId: older, content: 'Earlier event', isRead: true, createdAt }], nextCursor: null }
      : { data: [{ notificationId: id, content: 'You received a new message.', isRead, createdAt }], nextCursor: id })
    if (path === `/notifications/${id}/mark-read` && method === 'POST') {
      expect(route.request().headers()['x-csrf-token']).toBe('synthetic-bound-csrf')
      isRead = true
      return route.fulfill({ status: 204 })
    }
    if (path === `/notifications/${id}/destination`) return allowed
      ? json({ resourceType: 'CONVERSATION', resourceId: conversation, supplier: false })
      : error(404, 'RESOURCE_NOT_FOUND')
    return false
  }

  await page.goto('/notifications')
  await expect(page.getByRole('heading', { name: 'Notifications' })).toBeVisible()
  await expect(page.getByText('1 unread', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Open resource' }).click()
  await expect(page.getByRole('alert')).toContainText('unavailable to your account')
  await expect(page).toHaveURL(/\/notifications$/)
  await page.getByRole('button', { name: 'Mark as read' }).click()
  await expect(page.getByText('0 unread', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Mark as read' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Older notifications' }).click()
  await expect(page.getByText('Earlier event')).toBeVisible()
  await page.getByRole('button', { name: 'Newer notifications' }).click()
  allowed = true
  await page.getByRole('button', { name: 'Open resource' }).click()
  await expect(page).toHaveURL(new RegExp('/messages/' + conversation + '$'))
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})
