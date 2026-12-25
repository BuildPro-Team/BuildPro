import { test, expect } from '@playwright/test'
import { fixtureId } from './project-fixture.js'
import { materialProjectId, materialRequestsFixture } from './material-request-fixture.js'

const sharedEngineerRoles = ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']
const sharedManagerRoles = ['MANAGER', 'SITE_ENGINEER']
const writes = state => state.calls.filter(call => ['POST', 'PATCH', 'DELETE'].includes(call.method) && /material-request/.test(call.path))

for (const width of [320, 390, 768, 1024, 1440]) test(`Mixed-role Site Engineer drafts, edits and submits a shared Material Request at ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 }); const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles })
  await page.goto(`/projects/${materialProjectId}`)
  await page.getByRole('link', { name: 'Material Requests', exact: false }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material Requests' })).toBeVisible()
  await expect(page.getByText('No Material Requests found')).toBeVisible()
  await page.getByRole('button', { name: 'New Material Request' }).click()
  await page.getByLabel('Required date (optional)').fill('2026-12-01')
  await page.getByRole('button', { name: 'Create draft' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Material Request' })).toBeVisible()
  await expect(page.getByText('Draft', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Submit for approval' })).toBeDisabled()

  await page.getByRole('button', { name: 'Add item' }).click()
  await page.getByLabel('Search Materials').fill('cement'); await page.getByRole('button', { name: 'Search', exact: true }).click()
  await page.getByRole('button', { name: 'Choose Synthetic cement' }).click()
  const quantity = page.getByLabel('Quantity in bag'); await expect(quantity).toBeFocused()
  for (const bad of ['0', '1e3', '1.2345']) {
    await quantity.fill(bad); await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
    await expect(page.getByText(/Enter a quantity greater than 0/)).toBeVisible()
  }
  expect(writes(state).filter(call => call.path.endsWith('/items'))).toHaveLength(0)       // invalid input never leaves the browser
  await quantity.fill('12.500'); await page.getByLabel('Specification (optional)').fill('  Type I, sulfate resistant  ')
  await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
  const items = page.getByRole('list', { name: 'Requested items' })
  await expect(items).toContainText('12.500'); await expect(items).toContainText('bag'); await expect(items).toContainText('Type I, sulfate resistant')

  await page.getByRole('button', { name: 'Add item' }).click()
  await expect(page.getByText('Already requested')).toBeVisible()                            // duplicate lines are not offered
  await page.getByRole('button', { name: 'Choose Synthetic rebar' }).click()
  await page.getByLabel('Quantity in ton').fill('3'); await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
  await expect(items).toContainText('Synthetic rebar')

  await page.getByRole('button', { name: 'Edit Synthetic cement' }).click()
  await page.getByLabel('Quantity').fill('13'); await page.getByRole('button', { name: 'Save item' }).click()
  await expect(items).toContainText('13')
  expect(writes(state).at(-1).body).toEqual({ requestedQuantity: '13' })                        // PATCH sends only changed fields

  await page.getByRole('button', { name: 'Remove Synthetic rebar' }).click()
  const removal = page.getByRole('dialog', { name: 'Remove item?' })
  await expect(removal.getByRole('button', { name: 'Cancel' })).toBeFocused()
  await removal.getByRole('button', { name: 'Remove item' }).click()
  await expect(items).not.toContainText('Synthetic rebar')

  await page.getByRole('button', { name: 'Submit for approval' }).click()
  await page.getByRole('dialog', { name: 'Submit for approval?' }).getByRole('button', { name: 'Submit request' }).click()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval/ })).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  for (const call of writes(state)) {
    expect(call.csrf).toBe('synthetic-bound-csrf'); expect(call.authorization).toBe(false)
    if (!call.path.endsWith('/material-requests')) expect(call.ifMatch).toMatch(/^"mr-v1\.[A-Za-z0-9_-]{43}"$/)
    expect(Object.keys(call.body ?? {})).not.toContain('priority'); expect(Object.keys(call.body ?? {})).not.toContain('taskId')
  }
  await page.reload(); await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
})

for (const role of ['MANAGER', 'PROCUREMENT_OFFICER']) test(`${role} reads Material Requests without edit controls`, async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: role === 'MANAGER' ? sharedManagerRoles : [role], ownerId: fixtureId(77), seed: ['DRAFT'] })
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  await expect(page.getByText('Your access is read-only.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  if (role === 'MANAGER') {
    await expect(page.getByText('No requests pending approval')).toBeVisible()
    await page.getByLabel('Status', { exact: true }).selectOption('')
  }
  await page.getByRole('link', { name: 'Request by Synthetic Engineer' }).click()
  await expect(page.getByText('You have read-only access to this request.')).toBeVisible()
  await expect(page.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval|Change required date/ })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

test('a dual-role Manager opens the pending queue and can only review request content', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 900 })
  const state = await materialRequestsFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER'], seed: ['DRAFT', 'PENDING_APPROVAL', 'APPROVED'] })
  const reads = []
  page.on('request', request => {
    const url = new URL(request.url())
    if (url.pathname === `/api/v1/projects/${materialProjectId}/material-requests` && request.method() === 'GET') reads.push(url.searchParams.get('status'))
  })
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  const queue = page.getByRole('region', { name: 'Pending approval queue' })
  await expect(queue.getByRole('heading', { name: 'Pending approval queue' })).toBeVisible()
  const requests = queue.getByRole('list', { name: 'Material Requests' })
  await expect(requests.getByRole('listitem')).toHaveCount(1)
  await expect(requests).toContainText('Pending approval')
  expect(reads).toEqual(['PENDING_APPROVAL'])
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await requests.getByRole('link', { name: 'Request by Synthetic Engineer' }).click()
  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('Synthetic cement')
  await page.getByRole('link', { name: '← Back to Material Requests' }).click()
  await page.getByLabel('Status', { exact: true }).selectOption('DRAFT')
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  await page.getByRole('link', { name: 'Request by Synthetic Engineer' }).click()
  await expect(page.getByText('You have read-only access to this request.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Add item' })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

test('Manager queue clears inaccessible rows and reloads the current result without approval routes', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedManagerRoles, seed: ['PENDING_APPROVAL'] })
  state.mr.next = { method: 'GET', status: 503, code: 'MATERIAL_REQUEST_UNAVAILABLE' }
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  const queue = page.getByRole('region', { name: 'Pending approval queue' })
  await expect(queue.getByText(/temporarily unavailable/)).toBeVisible()
  await expect(queue.getByRole('list')).toHaveCount(0)
  await queue.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(queue.getByRole('link', { name: 'Request by Synthetic Engineer' })).toBeVisible()

  state.mr.next = { method: 'GET', status: 404, code: 'RESOURCE_NOT_FOUND' }
  await queue.getByRole('button', { name: 'Refresh Material Requests' }).click()
  await expect(queue.getByText(/outside your access/)).toBeVisible()
  await expect(queue.getByRole('list')).toHaveCount(0)
  state.mr.requests[0].status = 'APPROVED'
  await queue.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(queue.getByText('No requests pending approval')).toBeVisible()
  await expect(queue.getByRole('button', { name: /approve|reject|request modification/i })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
  expect(state.calls.some(call => call.path.endsWith('/decisions'))).toBe(false)
})

test('mixed-role Site Engineer cannot edit a peer request or a decided request', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, ownerId: fixtureId(77), seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await expect(page.getByText('You have read-only access to this request.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Submit for approval' })).toHaveCount(0)
  for (const status of ['APPROVED', 'REJECTED']) {
    state.mr.requests[0].status = status; await page.reload()
    await expect(page.getByText(`This request is ${status.toLowerCase()} and its content is read-only.`)).toBeVisible()
  }
})

test('mixed-role Site Engineer can resubmit a request returned for modification', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, seed: ['MODIFICATION_REQUESTED'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await expect(page.getByText('Modification requested', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Submit for approval' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Submit request' }).click()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
})

test('mixed-role Site Engineer retains an unsaved item draft after a stale revision', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await page.getByRole('button', { name: 'Edit Synthetic cement' }).click()
  await page.getByLabel('Quantity').fill('42.125')
  state.mr.next = { method: 'PATCH', status: 412, code: 'MATERIAL_REQUEST_VERSION_CONFLICT', change: mr => { mr.requests[0].items[0].specification = 'Changed elsewhere'; mr.requests[0].etag = '"mr-v1.' + 'Z'.repeat(43) + '"' } }
  await page.getByRole('button', { name: 'Save item' }).click()
  await expect(page.getByText('This request changed.', { exact: false })).toBeVisible()
  await expect(page.getByLabel('Quantity')).toHaveValue('42.125')
  await page.getByRole('button', { name: 'Save item' }).click()
  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('42.125')
  expect(writes(state).at(-1).ifMatch).toBe('"mr-v1.' + 'Z'.repeat(43) + '"')
})

const completedNotice = 'This Project is completed. Material Requests are read-only.'
const projectDetailPath = `/api/v1/projects/${materialProjectId}`

test('BP-04 completed Projects keep requests readable and suppress author actions', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, seed: ['DRAFT'] })
  state.projects[0].status = 'COMPLETED'
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  await expect(page.getByText(completedNotice)).toBeVisible()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  await page.getByRole('link', { name: 'Request by Synthetic Engineer' }).click()
  await expect(page.getByText(completedNotice)).toBeVisible()
  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('5 bag')
  await expect(page.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval|Change required date|Change linked Task/ })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

test('BP-04 completion during an open draft keeps item input and prevents a write', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await page.getByRole('button', { name: 'Edit Synthetic cement' }).click()
  const quantity = page.getByRole('textbox', { name: 'Quantity', exact: true })
  await quantity.fill('42.125')
  state.projects[0].status = 'COMPLETED'
  await page.getByRole('button', { name: 'Save item' }).click()
  await expect(page.getByText(completedNotice)).toBeVisible()
  await expect(quantity).toHaveValue('42.125')
  await expect(quantity).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Save item' })).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Submit for approval' })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
  expect(state.mr.requests[0].items[0].requestedQuantity).toBe('5')
})

test('BP-04 unavailable capability blocks a mixed-role author until a deliberate retry', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['SITE_ENGINEER', 'PROCUREMENT_OFFICER'], seed: ['DRAFT'] })
  const draft = state.mr.requests[0]
  const etag = draft.etag
  await page.goto(`/material-requests/${draft.materialRequestId}`)
  await page.getByRole('button', { name: 'Change required date' }).click()
  const date = page.getByRole('region', { name: 'Required date' }).getByLabel('Required date', { exact: true })
  const save = page.getByRole('button', { name: 'Save date' })
  await date.fill('2027-03-04')
  state.next = { method: 'GET', path: projectDetailPath, status: 503, code: 'PROJECT_UNAVAILABLE' }
  await save.click()
  await expect(page.getByText('Project status could not be checked. Reload and try again.')).toBeVisible()
  await expect(date).toHaveValue('2027-03-04')
  await expect(save).toBeDisabled()
  expect(writes(state)).toHaveLength(0)
  await page.getByRole('button', { name: 'Reload Project status' }).click()
  await expect(save).toBeEnabled()
  expect(writes(state)).toHaveLength(0)
  await save.click()
  await expect(page.getByText('Required date saved.')).toBeVisible()
  expect(writes(state).map(call => call.ifMatch)).toEqual([etag])
})

test('BP-04 a server rejection after preflight keeps the create form and refreshes Project status', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles })
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  await page.getByRole('button', { name: 'New Material Request' }).click()
  const date = page.getByLabel('Required date (optional)')
  await date.fill('2027-03-04')
  state.mr.next = { method: 'POST', status: 409, code: 'MATERIAL_REQUEST_INVALID_TRANSITION',
    change: () => { state.projects[0].status = 'COMPLETED' } }
  await page.getByRole('button', { name: 'Create draft' }).click()
  await expect(page.getByText(completedNotice)).toBeVisible()
  await expect(date).toHaveValue('2027-03-04')
  await expect(page.getByRole('button', { name: 'Create draft' })).toBeDisabled()
  expect(writes(state)).toHaveLength(1)
  expect(state.mr.requests).toHaveLength(0)
})

test('BP-04 a mixed-role Manager can review an active Project and keeps a comment when it completes', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['MANAGER', 'SITE_ENGINEER'], ownerId: fixtureId(77), seed: ['PENDING_APPROVAL'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  const decide = page.getByRole('button', { name: 'Submit decision' })
  await expect(decide).toBeEnabled()
  const comment = page.getByLabel('Comment (optional)')
  await comment.fill('Checked the quantities')
  state.projects[0].status = 'COMPLETED'
  await decide.click()
  await expect(page.getByText(completedNotice)).toBeVisible()
  await expect(decide).toBeDisabled()
  await expect(comment).toHaveValue('Checked the quantities')
  await expect(page.getByRole('heading', { name: 'Decision history' })).toBeVisible()
  expect(writes(state)).toHaveLength(0)
})

test('Supplier and invalid addresses are denied without calling the API', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['SUPPLIER'] })
  await page.goto(`/material-requests/${fixtureId(999)}`)
  await expect(page.getByRole('heading', { name: 'Material Requests unavailable' })).toBeVisible()
  expect(state.calls.some(call => /material-request/.test(call.path))).toBe(false)
})

test('signing out clears Material Request content', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineerRoles, seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('Synthetic cement')
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await expect(page.getByText('Synthetic cement')).toHaveCount(0)
})
