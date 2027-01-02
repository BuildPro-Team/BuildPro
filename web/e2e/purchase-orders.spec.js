import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

// Procurement-Officer-only and Supplier-only sessions use the architectural screens (procurement-workspace.spec.js and
// supplier-workspace.spec.js). The shared screens tested here still serve sessions that hold another business role,
// so these tests run as such sessions.
const sharedOfficer = ['PROCUREMENT_OFFICER', 'SITE_ENGINEER']

const [rfqId, itemId, firstId, secondId, quoteLineId, secondLineId, orderId, orderLineId] =
  Array.from({ length: 8 }, (_, index) => fixtureId(640 + index))
const rfqPath = '/rfqs/' + rfqId
const comparePath = rfqPath + '/quotation-comparison'
const issuePath = rfqPath + '/purchase-orders'
const tag = version => `"po-selection-v1.${version.toString(16).padStart(64, '0')}"`
const id = 'PO-019A2F32123470008000000000000286'
const time = '2026-11-27T18:00:00Z'
const rfq = { rfqId, projectId: fixtureId(1), title: 'Harbor expansion', currencyCode: 'ILS',
  submissionDeadline: time, status: 'ISSUED', items: [], sources: [], suppliers: [],
  canEdit: false, canIssue: false, canCancel: true }
const order = { purchaseOrderId: orderId, poNumber: id, rfqTitle: rfq.title, supplierName: 'Atlas Supply',
  currencyCode: 'ILS', status: 'ISSUED', orderedAt: time }
const detail = { order, paymentTerms: 'Net 30', total: '0.022725', items: [
  { purchaseOrderItemId: orderLineId, materialName: 'Cement', unit: 'bag',
    orderedQuantity: '2.250', unitPrice: '0.0101', lineTotal: '0.022725', estimatedDeliveryDays: 2 },
] }
const atlas = { quotationId: firstId, supplierName: 'Atlas Supply', paymentTerms: 'Net 30', items: [
  { quotationItemId: quoteLineId, rfqItemId: itemId, materialName: 'Cement', unit: 'bag',
    offeredQuantity: '2.500', unitPrice: '0.0101', estimatedDeliveryDays: 2 },
] }
const coast = { ...atlas, quotationId: secondId, supplierName: 'Coast Supply', paymentTerms: 'Net 15',
  items: [{ ...atlas.items[0], quotationItemId: secondLineId, unitPrice: '0.0199', estimatedDeliveryDays: 3 }] }

async function setup(page, role) {
  const state = await projectsFixture(page, { roles: role === 'PROCUREMENT_OFFICER' ? sharedOfficer : [role] })
  const data = { version: 1, issued: role === 'SUPPLIER' }
  const poArea = role === 'SUPPLIER' ? '/supplier/purchase-orders' : '/purchase-orders'
  state.before = async context => (await handle(context)) !== false
  function handle({ route, url, method, body, json, error }) {
    const path = url.pathname.slice('/api/v1'.length)
    if (path === rfqPath) return json({ ...rfq, canCancel: !data.issued }, 200, { ETag: `"rfq-v1.${'2'.repeat(64)}"` })
    if (path === comparePath) return json({
      rfqId, title: rfq.title, currencyCode: 'ILS', rfqStatus: 'ISSUED', submissionDeadline: time,
      canIssue: role === 'PROCUREMENT_OFFICER', offers: data.issued ? [coast] : [atlas, coast],
      demand: [{ rfqItemId: itemId, materialName: 'Cement', unit: 'bag', requestedQuantity: '5.000',
        remainingQuantity: data.issued ? '2.750' : '5.000', specification: 'Grade 42' }],
    }, 200, { ETag: tag(data.version) })
    if (path === issuePath && method === 'POST') {
      if (route.request().headers()['if-match'] !== tag(data.version)) return error(412, 'PO_VERSION_CONFLICT')
      if (route.request().headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
      expect(body).toEqual({ quotationId: firstId, items: [{ quotationItemId: quoteLineId, orderedQuantity: '2.250' }] })
      data.issued = true
      data.version++
      return json(detail, 201)
    }
    if (path === poArea) return json({ data: data.issued ? [order] : [], page: {
      number: 1, size: 25, totalItems: data.issued ? 1 : 0, totalPages: data.issued ? 1 : 0,
    } })
    if (path.startsWith(poArea + '/')) return path === poArea + '/' + orderId && data.issued
      ? json(detail) : error(404, 'RESOURCE_NOT_FOUND')
    return false
  }
  return { state, data }
}

test('Officer compares partial offers, safely reloads stale selection and issues an exact order', async ({ page }) => {
  const { state, data } = await setup(page, 'PROCUREMENT_OFFICER')
  await page.setViewportSize({ width: 390, height: 850 })
  await page.goto(rfqPath)
  await page.getByRole('link', { name: 'Compare quotations' }).click()
  await expect(page.getByRole('columnheader', { name: 'Atlas Supply' })).toBeVisible()
  await expect(page.getByText('0.0199 ILS per bag')).toBeVisible()
  await expect(page.getByText('Net 15')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)

  await page.getByRole('button', { name: 'Select offer from Atlas Supply' }).click()
  await page.getByLabel(/Ordered quantity for Cement/).fill('2.501')
  await page.getByRole('button', { name: 'Review order' }).click()
  await expect(page.getByRole('alert')).toContainText('offered and remaining')
  expect(state.calls.filter(call => call.method === 'POST')).toHaveLength(0)

  async function confirm() {
    await page.getByLabel(/Ordered quantity for Cement/).fill('2.250')
    await page.getByRole('button', { name: 'Review order' }).click()
    await page.getByRole('button', { name: 'Confirm issue' }).click()
  }
  data.version++
  await confirm()
  await expect(page.getByRole('alert')).toContainText('comparison changed')
  await page.getByRole('button', { name: 'Reload comparison' }).click()
  await page.getByRole('button', { name: 'Select offer from Atlas Supply' }).click()
  await confirm()
  await expect(page.getByRole('heading', { name: id })).toBeVisible()
  await expect(page.getByText('Total · 0.022725 ILS')).toBeVisible()
  const writes = state.calls.filter(call => call.method === 'POST' && call.path.endsWith(issuePath))
  expect(writes.map(call => call.ifMatch)).toEqual([tag(1), tag(2)])
  expect(writes.every(call => call.csrf === 'synthetic-bound-csrf' && !call.authorization)).toBe(true)

  await page.getByRole('link', { name: 'Back to purchase orders' }).click()
  await expect(page.getByRole('link', { name: id })).toBeVisible()
})

test('Manager compares without write controls and supplier sees only its issued order route', async ({ browser }) => {
  const manager = await browser.newPage()
  const supplier = await browser.newPage()
  try {
    await setup(manager, 'MANAGER')
    await manager.goto(comparePath)
    await expect(manager.getByRole('columnheader', { name: 'Atlas Supply' })).toBeVisible()
    await expect(manager.getByRole('button', { name: /select offer/i })).toHaveCount(0)

    const { state } = await setup(supplier, 'SUPPLIER')
    await supplier.goto('/')
    await supplier.getByRole('link', { name: 'Purchase Orders', exact: true }).click()
    await supplier.getByRole('link', { name: id }).click()
    await expect(supplier.getByText('Payment terms · Net 30')).toBeVisible()
    await expect(supplier.getByText('Coast Supply')).toHaveCount(0)
    await supplier.goto('/supplier/purchase-orders/' + fixtureId(999))
    await expect(supplier.getByRole('alert')).toContainText('unavailable')
    expect(state.calls.filter(call => call.path.includes('purchase-orders')).every(call =>
      call.path.startsWith('/api/v1/supplier/') && call.method === 'GET')).toBe(true)
  } finally {
    await manager.close()
    await supplier.close()
  }
})
