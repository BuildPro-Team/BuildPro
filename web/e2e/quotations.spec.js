import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

// Procurement-Officer-only and Supplier-only sessions use the architectural screens (procurement-workspace.spec.js and
// supplier-workspace.spec.js). The shared screens tested here still serve sessions that hold another business role,
// so these tests run as such sessions.
const sharedOfficer = ['PROCUREMENT_OFFICER', 'SITE_ENGINEER']
const sharedSupplier = ['SUPPLIER', 'SITE_ENGINEER']

const rfqId = fixtureId(501)
const quotationId = fixtureId(502)
const materialLine = fixtureId(503)
const otherLine = fixtureId(504)
const deadline = new Date(Date.now() + 2 * 86400000).toISOString()
const rfq = { rfqId, title: 'Harbor supplies', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: deadline,
  items: [
    { rfqItemId: materialLine, materialName: 'Portland cement', requestedQuantity: '5.000', unit: 'bag', specification: null },
    { rfqItemId: otherLine, materialName: 'Rebar', requestedQuantity: '2', unit: 'ton', specification: null },
  ] }
const quotationPath = '/supplier/quotations/' + quotationId
const workspacePath = '/supplier/rfqs/' + rfqId + '/quotations'
const tag = version => `"quote-v1.${version.toString(16).padStart(64, '0')}"`

async function quoteFixture(page, supplier) {
  const state = await projectsFixture(page, { roles: supplier ? sharedSupplier : sharedOfficer })
  let quote, version = 1
  const flags = { revoked: false }
  const line = { quotationItemId: fixtureId(505), rfqItemId: materialLine, materialName: 'Portland cement', unit: 'bag',
    offeredQuantity: '2.500', unitPrice: '0.0101', estimatedDeliveryDays: 2 }
  const submittedAt = new Date().toISOString()
  const history = { rfqId, quotationId, title: rfq.title, rfqStatus: 'CANCELLED', supplierName: 'Harbor Supply',
    currencyCode: 'ILS', submittedAt, items: [line], paymentTerms: 'Net 30' }
  state.before = async context => (await handle(context)) !== false
  function handle({ route, url, method, body, json, error }) {
    const path = url.pathname.slice('/api/v1'.length)
    const headers = route.request().headers()
    const success = (status = 200) => json(quote, status, { ETag: tag(version) })
    if (!supplier) {
      if (path === '/rfqs/' + rfqId + '/quotations') return json({ rfqId, title: rfq.title,
        currencyCode: 'ILS', rfqStatus: 'CANCELLED', data: [ { quotationId, supplierName: history.supplierName,
          submittedAt, itemCount: 1 } ], page: { number: 1, size: 25, totalItems: 1, totalPages: 1 } })
      if (path === '/quotations/' + quotationId) return json(history)
      return false
    }
    if (path === '/supplier/rfqs/' + rfqId) return json(rfq)
    if (![workspacePath, quotationPath, quotationPath + '/submit'].includes(path)) return false
    if (flags.revoked) return error(404, 'RESOURCE_NOT_FOUND')
    if (method === 'GET') {
      if (path === workspacePath) return json({ ...rfq, canCreate: !quote, quotationId: quote?.quotationId ?? null })
      return success()
    }
    if (headers['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
    if (path !== workspacePath && headers['if-match'] !== tag(version)) return error(412, 'QUOTATION_VERSION_CONFLICT')
    if (path.endsWith('/submit')) {
      quote = { ...quote, status: 'SUBMITTED', submittedAt, canEdit: false, canSubmit: false }
    } else {
      quote = { rfqId, quotationId, currencyCode: rfq.currencyCode, status: 'DRAFT', paymentTerms: body.paymentTerms,
        submittedAt: null, canEdit: true, canSubmit: body.items.length > 0, items: body.items.map(x => ({ ...line, ...x })) }
    }
    if (path === workspacePath) return success(201)
    version++
    return success()
  }
  return { state, flags }
}

test('Supplier drafts a partial exact-price offer, edits and submits it from the RFQ route', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 900 })
  const { state, flags } = await quoteFixture(page, true)
  await page.goto('/supplier/rfqs/' + rfqId)
  await page.getByRole('link', { name: 'Your quotation' }).click()
  await page.getByRole('button', { name: 'Create draft quotation' }).click()
  await page.getByRole('checkbox', { name: /Portland cement/ }).check()
  await page.getByLabel(/Portland cement.*quantity/).fill('2.500')
  await page.getByLabel(/Portland cement.*unit price/).fill('0.0101')
  await page.getByLabel(/Portland cement.*delivery days/).fill('2')
  await page.getByLabel('Payment terms (optional)').fill('Net 15')
  await page.getByRole('button', { name: 'Save draft quotation' }).click()
  await expect(page.getByRole('heading', { name: 'Draft quotation', exact: true })).toBeVisible()

  await page.getByRole('button', { name: 'Edit draft quotation' }).click()
  await page.getByLabel('Payment terms (optional)').fill('Net 30')
  await page.getByRole('button', { name: 'Save draft quotation' }).click()
  await expect(page.getByText('Payment terms · Net 30')).toBeVisible()
  await page.getByRole('button', { name: 'Submit quotation' }).click()
  await page.getByRole('button', { name: 'Confirm submission' }).click()
  await expect(page.getByRole('heading', { name: 'Submitted quotation', exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Edit draft quotation' })).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  const writes = state.calls.filter(x => x.method !== 'GET' && x.path.includes('/quotations'))
  expect(writes.map(x => x.method)).toEqual(['POST', 'PUT', 'POST'])
  expect(writes[0].body).toEqual({ currencyCode: 'ILS', paymentTerms: 'Net 15', items: [
    { rfqItemId: materialLine, offeredQuantity: '2.500', unitPrice: '0.0101', estimatedDeliveryDays: 2 },
  ] })
  expect(writes.slice(1).map(x => x.ifMatch)).toEqual([tag(1), tag(2)])
  expect(writes.every(x => x.csrf === 'synthetic-bound-csrf' && !x.authorization)).toBe(true)

  flags.revoked = true
  await page.reload()
  await expect(page.getByRole('alert')).toContainText('unavailable')
  await expect(page.getByText('Payment terms · Net 30')).toHaveCount(0)
})

test('Buyer opens read-only submitted history on a cancelled RFQ', async ({ page }) => {
  await quoteFixture(page, false)
  await page.goto('/rfqs/' + rfqId + '/quotations')
  await expect(page.getByText(/Cancelled RFQ/)).toBeVisible()
  await page.getByRole('link', { name: 'Harbor Supply' }).click()
  await expect(page.getByText('Payment terms · Net 30')).toBeVisible()
  await expect(page.getByText('2.500 bag · 0.0101 ILS per bag')).toBeVisible()
  await expect(page.getByRole('button', { name: /Edit draft|Submit quotation/ })).toHaveCount(0)
})
