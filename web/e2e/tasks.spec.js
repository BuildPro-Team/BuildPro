import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

test('assigned mixed-role engineer starts a Task from the shared compact Project workspace', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const state = await projectsFixture(page, { roles: ['SITE_ENGINEER', 'PROCUREMENT_OFFICER'] })
  const projectId = fixtureId(1)
  const taskId = fixtureId(230)
  let status = 'NOT_STARTED'
  let revision = 'A'
  const task = () => ({ taskId, projectId, title: 'Rebar layout', status, dueDate: '2020-01-01',
    assignedToUserId: fixtureId(10), assigneeName: 'Site Engineer', canManage: false, canOperate: true })
  const meta = { number: 1, size: 25, totalItems: 1, totalPages: 1 }
  const tag = () => '"task-v1.' + revision.repeat(43) + '"'
  state.before = async ({ url, json, route }) => {
    const path = url.pathname
    if (path === `/api/v1/projects/${projectId}/tasks`) {
      await json({ data: [task()], page: meta, canCreate: false })
    } else if (path === '/api/v1/tasks/' + taskId) {
      await json(task(), 200, { ETag: tag() })
    } else if (path === '/api/v1/tasks/' + taskId + '/material-requirements') {
      await json({ data: [], page: { ...meta, totalItems: 0, totalPages: 0 } })
    } else if (path === '/api/v1/tasks/' + taskId + '/start') {
      expect(route.request().headers()['if-match']).toBe(tag())
      expect(route.request().headers()['x-csrf-token']).toBe('synthetic-bound-csrf')
      status = 'IN_PROGRESS'
      revision = 'B'
      await json(task(), 200, { ETag: tag() })
    } else return false
    return true
  }
  await page.goto('/projects/' + projectId + '/tasks')
  await expect(page.getByRole('link', { name: 'Rebar layout' })).toBeVisible()
  await expect(page.getByText('Due', { exact: false }).filter({ hasText: 'Overdue' })).toBeVisible()
  await page.getByRole('link', { name: 'Rebar layout' }).click()
  await expect(page.getByRole('button', { name: 'Edit Task' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Start Task' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Start', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Complete Task' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})
