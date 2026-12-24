import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const projectId = fixtureId(1)
const rfqId = fixtureId(201)
const supplierId = fixtureId(202)
const itemId = fixtureId(203)
const demandId = fixtureId(204)
const requestId = fixtureId(205)
const tag = version => `"rfq-v1.${version.toString(16).padStart(64, '0')}"`
const pageDto = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })

async function rfqFixture(page, { supplier = false, draft = false, mixedRoles = false } = {}) {
  const state = await projectsFixture(page, { roles: [supplier ? 'SUPPLIER' : 'PROCUREMENT_OFFICER', ...(mixedRoles ? ['SITE_ENGINEER'] : [])] })
  const material = { materialId: fixtureId(206), materialName: 'Synthetic cement', unit: 'bag', specification: 'Grade 42', requiredDeliveryDate: null }
  const header = { rfqId, title: 'Cement supply', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: new Date(Date.now() + 2 * 86400000).toISOString() }
  const item = { ...material, rfqItemId: itemId, requestedQuantity: '2.500' }
  const sources = [{ rfqItemId: itemId, materialRequestId: requestId, materialRequestItemId: demandId, allocatedQuantity: '2.500' }]
  const invite = { supplierId, companyName: 'Synthetic Supply Co.', status: 'PENDING' }
  const record = {
    rfq: supplier ? header : draft ? { ...header, status: 'DRAFT' } : null,
    version: 1, nextIssueConflict: false, nextDetailFailure: null, sources,
  }
  const buyerDto = () => {
    const editable = record.rfq.status === 'DRAFT' && state.projects[0].status === 'ACTIVE'
    return {
      ...record.rfq, projectId, items: [{ ...item, requestedQuantity: record.sources[0].allocatedQuantity }], sources: record.sources,
      suppliers: [{ ...invite, status: { DRAFT: 'PENDING', ISSUED: 'INVITED', CANCELLED: 'REVOKED' }[record.rfq.status] }],
      canEdit: editable, canIssue: editable, canCancel: record.rfq.status !== 'CANCELLED',
    }
  }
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
    if (path === '/api/v1/rfqs/' + rfqId && method === 'GET') {
      if (record.nextDetailFailure) {
        const { status, code } = record.nextDetailFailure
        record.nextDetailFailure = null
        return error(status, code)
      }
      return versioned()
    }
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

async function openDraft(page) {
  await page.goto(`/rfqs/${rfqId}`)
  await page.getByRole('button', { name: 'Edit draft' }).click()
}

function draftWrites(state) {
  return state.calls.filter(call => call.method === 'PUT' && call.path === `/api/v1/rfqs/${rfqId}`)
}

test('a clean legacy editor reloads the current draft without confirmation', async ({ page }) => {
  const { state, record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  record.rfq.title = 'Current server draft'
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  await expect(page.getByLabel('Title', { exact: true })).toHaveValue('Current server draft')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  expect(draftWrites(state).map(call => call.ifMatch)).toEqual([tag(1)])
})

test('cancelled legacy reload keeps the edited draft and sends no reload request', async ({ page }) => {
  const { state, record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  // A removal changes the draft even when no input change event fires.
  await page.getByRole('button', { name: 'Remove Synthetic Supply Co.' }).click()
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  const dialog = page.getByRole('dialog', { name: 'Reload latest RFQ' })
  await expect(dialog).toContainText('replaces your unsaved RFQ changes')
  await dialog.getByRole('button', { name: 'Cancel', exact: true }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('checkbox', { name: 'Synthetic Supply Co.' })).not.toBeChecked()
  await expect(page.getByRole('button', { name: 'Reload latest RFQ' })).toBeFocused()
  expect(state.calls.filter(call => call.method === 'GET' && call.path === `/api/v1/rfqs/${rfqId}`)).toHaveLength(1)
  expect(draftWrites(state)).toHaveLength(1)
})

test('legacy RFQ reload confirmation shows Arabic title and action', async ({ page }) => {
  const { record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await page.addInitScript(() => localStorage.setItem('buildpro.language', 'ar'))
  await page.goto(`/rfqs/${rfqId}`)
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await page.getByRole('button', { name: 'تعديل المسودة', exact: true }).click()
  await page.getByLabel('العنوان', { exact: true }).fill('Unsaved local title')
  record.version++
  await page.getByRole('button', { name: 'حفظ المسودة', exact: true }).click()

  const reloadTitle = 'إعادة تحميل أحدث طلب عرض أسعار'
  await page.getByRole('button', { name: reloadTitle, exact: true }).click()
  const dialog = page.getByRole('dialog', { name: reloadTitle, exact: true })
  await expect(dialog).toBeVisible()
  await expect(dialog.getByRole('button', { name: 'إعادة التحميل', exact: true })).toBeVisible()
})

test('confirmed legacy reload replaces draft values and the next save uses the new ETag', async ({ page }) => {
  const { state, record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  const title = page.getByLabel('Title', { exact: true })
  const quantity = page.getByLabel(/Quantity for Synthetic cement/)
  await title.fill('Unsaved local title')
  await quantity.fill('3.000')
  await page.getByRole('button', { name: 'Remove Synthetic Supply Co.' }).click()
  record.rfq.title = 'Saved remote title'
  record.rfq.currencyCode = 'JOD'
  record.sources[0].allocatedQuantity = '4.000'
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  await expect(title).toHaveValue('Unsaved local title')

  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  await page.getByRole('dialog', { name: 'Reload latest RFQ' }).getByRole('button', { name: 'Reload', exact: true }).click()
  await expect(title).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Saved remote title' })).toBeVisible()
  expect(draftWrites(state).map(call => call.ifMatch)).toEqual([tag(1)])

  await page.getByRole('button', { name: 'Edit draft' }).click()
  await expect(title).toHaveValue('Saved remote title')
  await expect(page.getByLabel('Currency (ISO 4217)')).toHaveValue('JOD')
  await expect(quantity).toHaveValue('4.000')
  await expect(page.getByRole('checkbox', { name: 'Synthetic Supply Co.' })).toBeChecked()
  await title.fill('Deliberate update after reload')
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('heading', { name: 'Deliberate update after reload' })).toBeVisible()
  const writes = draftWrites(state)
  expect(writes.map(call => call.ifMatch)).toEqual([tag(1), tag(2)])
  expect(writes[1].body).toMatchObject({
    title: 'Deliberate update after reload',
    currencyCode: 'JOD',
    sources: [{ materialRequestItemId: demandId, allocatedQuantity: '4.000' }],
    supplierIds: [supplierId],
  })
})

test('failed legacy reload preserves unsaved values without retrying the write', async ({ page }) => {
  const { state, record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  const title = page.getByLabel('Title', { exact: true })
  const quantity = page.getByLabel(/Quantity for Synthetic cement/)
  await title.fill('Keep this local title')
  await quantity.fill('3.000')
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  record.nextDetailFailure = { status: 503, code: 'RFQ_UNAVAILABLE' }
  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  const dialog = page.getByRole('dialog', { name: 'Reload latest RFQ' })
  await dialog.getByRole('button', { name: 'Reload', exact: true }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('alert')).toContainText('RFQs are temporarily unavailable')
  await expect(title).toHaveValue('Keep this local title')
  await expect(quantity).toHaveValue('3.000')
  await expect(page.getByRole('button', { name: 'Reload latest RFQ' })).toBeEnabled()
  expect(draftWrites(state).map(call => call.ifMatch)).toEqual([tag(1)])
})

test('legacy reload removes edit actions when the Project becomes completed', async ({ page }) => {
  const { state, record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  await page.getByLabel('Title', { exact: true }).fill('Unsaved local title')
  state.projects[0].status = 'COMPLETED'
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  await page.getByRole('dialog', { name: 'Reload latest RFQ' }).getByRole('button', { name: 'Reload', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Cement supply' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Save draft' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Edit draft' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Issue RFQ' })).toHaveCount(0)
  expect(draftWrites(state).map(call => call.ifMatch)).toEqual([tag(1)])
})

test('denied legacy reload clears RFQ data and editing controls', async ({ page }) => {
  const { record } = await rfqFixture(page, { draft: true, mixedRoles: true })
  await openDraft(page)
  await page.getByLabel('Title', { exact: true }).fill('Unsaved local title')
  record.version++
  await page.getByRole('button', { name: 'Save draft' }).click()
  await expect(page.getByRole('alert')).toContainText('The RFQ has changed')
  record.nextDetailFailure = { status: 403, code: 'ACCESS_DENIED' }
  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
  await page.getByRole('dialog', { name: 'Reload latest RFQ' }).getByRole('button', { name: 'Reload', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('unavailable to your account')
  await expect(page.getByRole('heading', { name: 'Cement supply' })).toHaveCount(0)
  await expect(page.getByLabel('Title', { exact: true })).toHaveCount(0)
})

test('Mixed-role Procurement drafts, updates, issues and cancels a shared RFQ at a narrow viewport', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const { state, record } = await rfqFixture(page, { mixedRoles: true })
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

test('Mixed-role Supplier invitation detail clears after a revocation read', async ({ page }) => {
  const { record } = await rfqFixture(page, { supplier: true, mixedRoles: true })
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
