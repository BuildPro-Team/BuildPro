import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

// Procurement-Officer-only and Supplier-only sessions use the architectural screens (procurement-workspace.spec.js and
// supplier-workspace.spec.js). The shared screens tested here still serve sessions that hold another business role,
// so these tests run as such sessions.
const sharedOfficer = ['PROCUREMENT_OFFICER', 'SITE_ENGINEER']
const sharedSupplier = ['SUPPLIER', 'SITE_ENGINEER']

const projectId = fixtureId(1)
const rfqId = fixtureId(201)
const supplierId = fixtureId(202)
const itemId = fixtureId(203)
const demandId = fixtureId(204)
const requestId = fixtureId(205)
const tag = version => `"rfq-v1.${version.toString(16).padStart(64, '0')}"`
const pageDto = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })

async function rfqFixture(page, { supplier = false, roles = supplier ? sharedSupplier : sharedOfficer } = {}) {
  const state = await projectsFixture(page, { roles })
  const material = { materialId: fixtureId(206), materialName: 'Synthetic cement', unit: 'bag', specification: 'Grade 42', requiredDeliveryDate: null }
  const header = { rfqId, title: 'Cement supply', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: new Date(Date.now() + 2 * 86400000).toISOString() }
  const item = { ...material, rfqItemId: itemId, requestedQuantity: '2.500' }
  const sources = [{ rfqItemId: itemId, materialRequestId: requestId, materialRequestItemId: demandId, allocatedQuantity: '2.500' }]
  const invite = { supplierId, companyName: 'Synthetic Supply Co.', status: 'PENDING' }
  const record = { rfq: supplier ? header : null, version: 1, nextIssueConflict: false }
  const buyerDto = () => ({
    ...record.rfq, projectId, items: [item], sources,
    suppliers: [{ ...invite, status: { DRAFT: 'PENDING', ISSUED: 'INVITED', CANCELLED: 'REVOKED' }[record.rfq.status] }],
    canEdit: record.rfq.status === 'DRAFT', canIssue: record.rfq.status === 'DRAFT', canCancel: record.rfq.status !== 'CANCELLED',
  })
  state.before = async context => (await handle(context)) !== false
  function handle({ route, url, method, body, json, error }) {
    const path = url.pathname
    const headers = route.request().headers()
    const versioned = (status = 200) => json(buyerDto(), status, { ETag: tag(record.version) })
    if (path === '/api/v1/supplier/rfqs') {
      return json(pageDto(record.rfq?.status === 'ISSUED' ? [record.rfq] : []))
    }
    if (path === '/api/v1/supplier/rfqs/' + rfqId) {
      return record.rfq?.status === 'ISSUED' ? json({ ...record.rfq, items: [item] }) : error(404, 'RESOURCE_NOT_FOUND')
    }
    if (path === '/api/v1/suppliers') return json(pageDto([invite]))
    if (path === `/api/v1/projects/${projectId}/rfq-source-items`) {
      return json(pageDto([{ ...material, materialRequestId: requestId, materialRequestItemId: demandId, approvedQuantity: '10.000', availableQuantity: '7.500' }]))
    }
    if (method !== 'GET' && headers['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
    if (path === `/api/v1/projects/${projectId}/rfqs`) {
      if (method === 'GET') return json({ ...pageDto(record.rfq ? [record.rfq] : []), canCreate: true })
      record.rfq = { ...header, title: body.title, status: 'DRAFT', submissionDeadline: body.submissionDeadline }
      return versioned(201)
    }
    if (path === '/api/v1/rfqs/' + rfqId && method === 'GET') return versioned()
    if (path.startsWith('/api/v1/rfqs/' + rfqId)) {
      if (headers['if-match'] !== tag(record.version)) return error(412, 'RFQ_VERSION_CONFLICT')
      if (path.endsWith('/issue') && record.nextIssueConflict) {
        record.nextIssueConflict = false
        return error(409, 'RFQ_ALLOCATION_CONFLICT')
      }
      if (path.endsWith('/issue')) record.rfq.status = 'ISSUED'
      if (path.endsWith('/cancel')) record.rfq.status = 'CANCELLED'
      if (method === 'PUT') record.rfq.title = body.title
      record.version++
      return versioned()
    }
    return false
  }
  return { state, record }
}

for (const architectural of [false, true]) {
  test(`${architectural ? 'Procurement workspace' : 'Shared RFQ editor'} reloads saved draft values after a version conflict`, async ({ page }) => {
    const { record } = await rfqFixture(page, architectural ? { roles: ['PROCUREMENT_OFFICER'] } : {})
    record.rfq = { rfqId, title: 'Original draft', currencyCode: 'ILS', status: 'DRAFT',
      submissionDeadline: new Date(Date.now() + 2 * 86400000).toISOString() }
    await page.goto(`/rfqs/${rfqId}${architectural ? '/edit' : ''}`)
    const edit = page.getByRole('button', { name: 'Edit draft', exact: true })
    if (architectural) {
      await page.getByRole('button', { name: 'Next stage' }).click()
      await page.getByRole('button', { name: 'Next stage' }).click()
    } else await edit.click()
    const title = page.getByLabel('Title', { exact: true })
    await title.fill('Unsaved local title')
    record.rfq.title = 'Saved remote title'
    record.version++
    await page.getByRole('button', { name: 'Save draft', exact: true }).click()
    await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
    const confirmation = page.getByRole('dialog', { name: 'Reload latest RFQ' })
    await expect(confirmation).toContainText('replaces your unsaved RFQ changes')
    await confirmation.getByRole('button', { name: 'Reload', exact: true }).click()
    if (!architectural) await edit.click()
    await expect(title).toHaveValue('Saved remote title')
  })
}

test('Procurement drafts, updates, issues and cancels at a narrow viewport', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const { state, record } = await rfqFixture(page)
  await page.goto(`/projects/${projectId}/rfqs`)
  await page.getByRole('button', { name: 'Create RFQ draft' }).click()
  await page.getByLabel('Title', { exact: true }).fill('Cement supply')
  await page.getByLabel('Currency (ISO 4217)').fill('ILS')
  await page.getByLabel('Response deadline (local time)').fill(new Date(Date.now() + 2 * 86400000).toISOString().slice(0, 16))
  await page.getByRole('checkbox', { name: /Synthetic cement/ }).check()
  await page.getByLabel(/Quantity for Synthetic cement/).fill('0')
  await page.getByRole('checkbox', { name: 'Synthetic Supply Co.' }).check()
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByText(/positive quantity/)).toBeVisible()
  await page.getByLabel(/Quantity for Synthetic cement/).fill('2.500')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('heading', { name: 'Cement supply', exact: true })).toBeVisible()

  await page.getByRole('button', { name: 'Edit draft' }).click()
  await page.getByLabel('Title', { exact: true }).fill('Harbor cement supply')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('heading', { name: 'Harbor cement supply' })).toBeVisible()
  record.nextIssueConflict = true
  await page.getByRole('button', { name: 'Issue RFQ' }).click()
  await page.getByRole('button', { name: 'Confirm issue' }).click()
  await expect(page.getByRole('alert')).toContainText('already claimed')
  await page.getByRole('button', { name: 'Issue RFQ' }).click()
  await page.getByRole('button', { name: 'Confirm issue' }).click()
  await expect(page.getByText('Issued', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Edit draft' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Cancel RFQ' }).click()
  await page.getByRole('button', { name: 'Confirm cancellation' }).click()
  await expect(page.getByText('Cancelled', { exact: true })).toBeVisible()
  await expect(page.getByText('Synthetic Supply Co. · Revoked')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  const writes = state.calls.filter(call => call.method !== 'GET' && call.path.includes('/rfqs'))
  expect(writes[0].body.sources).toEqual([{ materialRequestItemId: demandId, allocatedQuantity: '2.500' }])
  expect(writes[0].body.supplierIds).toEqual([supplierId])
  for (const write of writes) {
    expect(write.csrf).toBe('synthetic-bound-csrf')
    expect(write.authorization).toBe(false)
  }
  expect(writes.slice(1).map(write => write.ifMatch)).toEqual([tag(1), tag(2), tag(2), tag(3)])
})

test('Supplier invitation detail clears after a revocation read', async ({ page }) => {
  const { record } = await rfqFixture(page, { supplier: true })
  await page.goto('/supplier/rfqs')
  await page.getByRole('link', { name: 'Cement supply' }).click()
  await expect(page.getByText(/Synthetic cement/)).toBeVisible()
  await expect(page.getByText('Invited suppliers')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Cancel RFQ' })).toHaveCount(0)
  record.rfq.status = 'CANCELLED'
  await page.reload()
  await expect(page.getByRole('alert')).toContainText('unavailable')
  await expect(page.getByText(/Synthetic cement/)).toHaveCount(0)
})
