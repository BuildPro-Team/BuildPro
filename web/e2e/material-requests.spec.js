import { test, expect } from '@playwright/test'
import { fixtureId } from './project-fixture.js'
import { materialProjectId, materialRequestsFixture } from './material-request-fixture.js'

// Site-Engineer-only sessions use the Site Engineer architectural workspace (site-engineer-workspace.spec.js). The shared
// screens tested here still serve engineers who hold another buyer role, so these tests run as such a session.
const sharedEngineer = ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']

const writes = state => state.calls.filter(call => ['POST', 'PATCH', 'DELETE'].includes(call.method) && /material-request/.test(call.path))

for (const width of [320, 390, 768, 1024, 1440]) test(`Site Engineer drafts, edits and submits a Material Request at ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 }); const state = await materialRequestsFixture(page, { roles: sharedEngineer })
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

test('MANAGER monitors Material Requests in the Demand Gallery without edit controls', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['MANAGER'], ownerId: fixtureId(77), seed: ['DRAFT', 'PENDING_APPROVAL'] })
  await page.goto(`/projects/${materialProjectId}/material-requests`)
  await expect(page.getByRole('heading', { level: 1, name: 'Construction Demand Gallery' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
  const gallery = page.getByRole('list', { name: 'Material Requests' })
  await expect(gallery.locator(':scope > li')).toHaveCount(2)
  await page.getByRole('group', { name: 'Filter by request status' }).getByRole('button', { name: /Pending approval/ }).click()
  await expect(gallery.locator(':scope > li')).toHaveCount(1)
  await gallery.getByRole('button', { name: 'Inspect the request from Synthetic Engineer' }).click()
  const drawer = page.getByRole('dialog')
  await expect(drawer).toContainText('Synthetic cement')
  await expect(drawer.getByRole('link', { name: 'Review in Approval Center' })).toHaveAttribute('href', /\/approvals\/[0-9a-f-]{36}$/)
  await expect(drawer.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval/ })).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(drawer).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

for (const role of ['PROCUREMENT_OFFICER']) test(`${role} reads Material Requests without edit controls`, async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: [role], ownerId: fixtureId(77), seed: ['DRAFT'] })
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

test('Approval Center recovers from an unavailable or emptied queue without decision writes', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['MANAGER'], seed: ['PENDING_APPROVAL'] })
  state.mr.next = { method: 'GET', status: 503, code: 'MATERIAL_REQUEST_UNAVAILABLE' }
  await page.goto(`/projects/${materialProjectId}/approvals`)
  const queue = page.getByRole('region', { name: 'Approval Center' })
  await expect(queue.getByRole('alert')).toContainText(/temporarily unavailable/)
  await queue.getByRole('button', { name: 'Try again' }).click()
  await expect(queue.getByRole('button', { name: /Synthetic Engineer/ })).toBeVisible()
  await expect(page.getByRole('heading', { level: 2, name: 'Requested by Synthetic Engineer' })).toBeVisible()
  state.mr.requests[0].status = 'APPROVED'
  await page.reload()
  await expect(page.getByText('No requests awaiting a decision')).toBeVisible()
  await expect(page.getByRole('button', { name: /^(Approve Request|Reject|Request Modification)$/ })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

test('another Site Engineer’s request and submitted requests stay read-only', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineer, ownerId: fixtureId(77), seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await expect(page.getByText('You have read-only access to this request.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Submit for approval' })).toHaveCount(0)
  for (const status of ['APPROVED', 'REJECTED']) {
    state.mr.requests[0].status = status; await page.reload()
    await expect(page.getByText(`This request is ${status.toLowerCase()} and its content is read-only.`)).toBeVisible()
  }
})

test('Modification requested is editable by the originator again', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineer, seed: ['MODIFICATION_REQUESTED'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  await expect(page.getByText('Modification requested', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Submit for approval' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Submit request' }).click()
  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
})

test('a stale revision keeps the unsaved item draft and loads the latest request', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: sharedEngineer, seed: ['DRAFT'] })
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

test('Supplier and invalid addresses are denied without calling the API', async ({ page }) => {
  const state = await materialRequestsFixture(page, { roles: ['SUPPLIER'] })
  await page.goto(`/material-requests/${fixtureId(999)}`)
  await expect(page.getByRole('heading', { name: 'Material Requests unavailable' })).toBeVisible()
  expect(state.calls.some(call => /material-request/.test(call.path))).toBe(false)
})

test('signing out clears Material Request content', async ({ page }) => {
  const state = await materialRequestsFixture(page, { seed: ['DRAFT'] })
  await page.goto(`/material-requests/${state.mr.requests[0].materialRequestId}`)
  // Engineer-only session: the request tracking document lists the material lines.
  await expect(page.locator('.sw-doc-lines')).toContainText('Synthetic cement')
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.getByText('Synthetic cement')).toHaveCount(0)
})
