import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

// Site-Engineer-only sessions use the Site Engineer architectural workspace (site-engineer-workspace.spec.js). The shared
// screens tested here still serve engineers who hold another buyer role, so these tests run as such a session.
const sharedEngineer = ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']

const [orderId, lineId, deliveryId, deliveryLineId] = Array.from({ length: 4 }, (_, i) => fixtureId(800 + i))
const path = '/deliveries/' + deliveryId
const receiptPath = path + '/items/' + deliveryLineId + '/receive'
const stamp = '2026-11-28T08:00:00Z'
const order = { purchaseOrderId: orderId, poNumber: 'PO-019A2F32123470008000000000000800', rfqTitle: 'Harbor extension', supplierName: 'Atlas Supply' }
const tag = value => `"delivery-v1.${value.toString(16).padStart(64, '0')}"`

test('Assigned engineer confirms full actual receiving after a stale revision', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const state = await projectsFixture(page, { roles: sharedEngineer })
  let version = 1
  let received = false

  state.before = async args => (await dispatch(args)) !== false
  function dispatch({ route, url, method, body, json, error }) {
    const endpoint = url.pathname.slice('/api/v1'.length)
    if (endpoint === receiptPath && method === 'POST') {
      if (route.request().headers()['if-match'] !== tag(version)) return error(412, 'DELIVERY_VERSION_CONFLICT')
      if (route.request().headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
      expect(body).toEqual({
        receivedQuantity: '3.500', acceptedQuantity: '2.000',
        discrepancies: [{ type: 'DAMAGED', affectedQuantity: '1.000', description: 'Wet cement' }],
      })
      received = true
      version++
    } else if (endpoint !== path || method !== 'GET') {
      return false
    }

    const shipment = { deliveryId, order, status: 'DELIVERED', expectedDeliveryDate: '2026-12-01',
      dispatchedAt: stamp, deliveredAt: stamp, itemCount: 1, confirmedCount: received ? 1 : 0 }
    const item = { deliveryItemId: deliveryLineId, purchaseOrderItemId: lineId, materialName: 'Cement', unit: 'bag',
      shippedQuantity: '3.000', receivedQuantity: received ? '3.500' : null, acceptedQuantity: received ? '2.000' : null,
      receivedAt: received ? stamp : null, receiverName: received ? 'Site Engineer' : null,
      discrepancies: received ? [
        { type: 'DAMAGED', affectedQuantity: '1.000', description: 'Wet cement' },
        { type: 'EXCESS', affectedQuantity: '0.500', description: null },
      ] : [] }
    return json({ shipment, items: [item], canReceive: !received, canDispatch: false,
      fulfillment: [{ purchaseOrderItemId: lineId, materialName: 'Cement', unit: 'bag', orderedQuantity: '5.000',
        shippedQuantity: '3.000', receivedQuantity: received ? '3.500' : '0', acceptedQuantity: received ? '2.000' : '0',
        remainingQuantity: received ? '3.000' : '5.000', availableToShip: received ? '3.000' : '2.000' }],
    }, 200, { ETag: tag(version) })
  }

  await page.goto(path)
  await page.getByRole('button', { name: 'Receive Cement' }).click()
  await page.getByLabel('Actual received quantity').fill('3.500')
  await page.getByLabel('Accepted quantity').fill('2.000')
  await page.getByRole('button', { name: 'Review receipt' }).click()
  await expect(page.getByRole('alert')).toContainText('Account for the unaccepted')
  expect(state.calls.filter(call => call.method === 'POST')).toHaveLength(0)

  async function confirm() {
    await page.getByLabel('Damaged quantity').fill('1.000')
    await page.getByLabel('Damaged description (optional)').fill('Wet cement')
    await page.getByRole('button', { name: 'Review receipt' }).click()
    await page.getByRole('button', { name: 'Confirm receipt' }).click()
  }
  version++
  await confirm()
  await expect(page.getByRole('alert')).toContainText('Delivery information changed')
  await page.getByRole('button', { name: 'Reload shipment' }).click()
  await page.getByRole('button', { name: 'Receive Cement' }).click()
  await page.getByLabel('Actual received quantity').fill('3.500')
  await page.getByLabel('Accepted quantity').fill('2.000')
  await confirm()
  await expect(page.getByText('Received 3.500 · Accepted 2.000 bag', { exact: true })).toBeVisible()
  await expect(page.getByText('Excess · 0.500 bag', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Receive Cement' })).toHaveCount(0)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(state.calls.filter(call => call.method === 'POST').map(call => call.ifMatch)).toEqual([tag(1), tag(2)])
})
