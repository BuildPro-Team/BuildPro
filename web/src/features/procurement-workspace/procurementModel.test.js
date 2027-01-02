import assert from 'node:assert/strict'
import test from 'node:test'
import {
  allocationIssues, boardColumns, canShip, deadlineState, isProcurementExperience, isSupplierExperience, lineAmount, milli, minQuantity,
  orderSelection, previewTotal, quantityIssue, quotationLines, remainingLabel, share, shipmentSelection,
} from './procurementModel.js'
import { procurementScreen, supplierScreen } from './experienceRoutes.js'

const org = '019a2f32-1234-7000-8000-000000000002'
const id = value => `019a2f32-1234-7000-8000-${value.toString(16).padStart(12, '0')}`

test('architectural experiences apply only to single-role organization sessions', () => {
  assert.equal(isProcurementExperience({ organizationId: org, roles: ['PROCUREMENT_OFFICER'] }), true)
  assert.equal(isProcurementExperience({ organizationId: org, roles: ['PROCUREMENT_OFFICER', 'MANAGER'] }), false)
  assert.equal(isProcurementExperience({ organizationId: org, roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] }), false)
  assert.equal(isProcurementExperience({ organizationId: null, roles: ['PROCUREMENT_OFFICER'] }), false)
  assert.equal(isProcurementExperience({ organizationId: org, roles: ['PROCUREMENT_OFFICER', 'SYSTEM_ADMINISTRATOR'] }), true, 'no business role is merged in')
  assert.equal(isSupplierExperience({ organizationId: org, roles: ['SUPPLIER'] }), true)
  assert.equal(isSupplierExperience({ organizationId: org, roles: ['SUPPLIER', 'PROCUREMENT_OFFICER'] }), false)
  assert.equal(isSupplierExperience({ organizationId: null, roles: ['SUPPLIER'] }), false)
  assert.equal(isSupplierExperience({ organizationId: org, roles: ['MANAGER'] }), false)
})

test('quantities are validated exactly and never rounded into valid values', () => {
  assert.equal(milli('2.5'), 2500n)
  assert.equal(milli('2.5005'), null)
  assert.equal(quantityIssue('2.5005', '10'), 'FORMAT')
  assert.equal(quantityIssue('1e3', '10000'), 'FORMAT')
  assert.equal(quantityIssue('-1', '10'), 'FORMAT')
  assert.equal(quantityIssue('0', '10'), 'POSITIVE')
  assert.equal(quantityIssue('0.000', '10'), 'POSITIVE')
  assert.equal(quantityIssue('', '10'), 'REQUIRED')
  assert.equal(quantityIssue('', '10', { allowBlank: true }), null)
  assert.equal(quantityIssue('10.001', '10'), 'LIMIT')
  assert.equal(quantityIssue('10.000', '10'), null)
  assert.equal(minQuantity('7.5', '12'), '7.5')
  assert.equal(minQuantity('7.5', '0'), '0')
})

test('approved demand is allocated once per request line and never above its available quantity', () => {
  const demand = { [id(1)]: { materialRequestItemId: id(1), availableQuantity: '7.500' }, [id(2)]: { materialRequestItemId: id(2), availableQuantity: '0' } }
  const selected = {
    [id(1)]: { materialRequestItemId: id(1), quantity: '7.501' },
    [id(2)]: { materialRequestItemId: id(2), quantity: '1' },
    [id(3)]: { materialRequestItemId: id(3), quantity: '2', limit: null },
  }
  assert.deepEqual(allocationIssues(selected, demand), { [id(1)]: 'LIMIT', [id(2)]: 'LIMIT' })
  assert.deepEqual(allocationIssues({ [id(1)]: { materialRequestItemId: id(1), quantity: '7.5' } }, demand), {})
  assert.equal(Object.keys(selected).length, 3, 'a request line key can hold only one allocation')
})

test('purchase-order selection respects offered and remaining quantities and totals exactly', () => {
  const offer = { items: [
    { quotationItemId: id(11), rfqItemId: id(21), offeredQuantity: '10', unitPrice: '19.9999' },
    { quotationItemId: id(12), rfqItemId: id(22), offeredQuantity: '5', unitPrice: '0.1' },
    { quotationItemId: id(13), rfqItemId: id(23), offeredQuantity: '4', unitPrice: '3' },
  ] }
  const remaining = { [id(21)]: '1.005', [id(22)]: '3', [id(23)]: '0' }
  const result = orderSelection(offer, { [id(11)]: '1.005', [id(12)]: '0.3' }, remaining)
  assert.deepEqual(result.issues, {})
  assert.equal(result.total, '20.1298995', '1.005 × 19.9999 + 0.3 × 0.1 without binary floating point drift')
  assert.equal(lineAmount('0.3', '0.1'), '0.03')
  assert.deepEqual(orderSelection(offer, { [id(12)]: '3.001' }, remaining).issues, { [id(12)]: 'LIMIT' })
  assert.deepEqual(orderSelection(offer, { [id(13)]: '1' }, remaining).issues, { [id(13)]: 'LIMIT' }, 'zero remaining demand cannot be ordered')
  assert.equal(orderSelection(offer, {}, remaining).items.length, 0)
})

test('quotation lines allow partial offers and report invalid prices or days instead of rounding them', () => {
  const items = [{ rfqItemId: id(31), requestedQuantity: '2.500' }, { rfqItemId: id(32), requestedQuantity: '1' }]
  const ok = quotationLines(items, { [id(31)]: { offeredQuantity: '2.5', unitPrice: '12.3456', days: '3' } })
  assert.deepEqual(ok.issues, {})
  assert.deepEqual(ok.lines, [{ rfqItemId: id(31), offeredQuantity: '2.5', unitPrice: '12.3456', estimatedDeliveryDays: 3 }])
  assert.equal(ok.total, '30.864')
  assert.deepEqual(quotationLines(items, { [id(31)]: { offeredQuantity: '2.5', unitPrice: '12.34567', days: '' } }).issues, { [id(31)]: 'PRICE' })
  assert.deepEqual(quotationLines(items, { [id(31)]: { offeredQuantity: '2.6', unitPrice: '1', days: '' } }).issues, { [id(31)]: 'LIMIT' })
  assert.deepEqual(quotationLines(items, { [id(32)]: { offeredQuantity: '1', unitPrice: '1', days: '1.5' } }).issues, { [id(32)]: 'DAYS' })
  assert.equal(previewTotal([]), null)
})

test('shipments use the server availableToShip quantity and handle zero remaining lines', () => {
  const lines = [
    { purchaseOrderItemId: id(41), availableToShip: '4.250' },
    { purchaseOrderItemId: id(42), availableToShip: '0' },
  ]
  assert.equal(canShip(lines[0]), true)
  assert.equal(canShip(lines[1]), false)
  assert.deepEqual(shipmentSelection(lines, { [id(41)]: '4.25' }), { items: [{ purchaseOrderItemId: id(41), shippedQuantity: '4.25' }], issues: {} })
  assert.deepEqual(shipmentSelection(lines, { [id(41)]: '4.251' }).issues, { [id(41)]: 'LIMIT' })
  assert.deepEqual(shipmentSelection(lines, { [id(42)]: '1' }).issues, { [id(42)]: 'LIMIT' })
  assert.equal(share('3', '4'), 75)
  assert.equal(share('5', '4'), 100)
  assert.equal(share('1', '0'), 0)
})

test('deadlines, countdowns and board columns read server values only', () => {
  const now = Date.parse('2026-12-11T10:00:00Z')
  assert.equal(deadlineState('2026-12-11T09:00:00Z', now).state, 'PASSED')
  assert.equal(deadlineState('2026-12-12T09:00:00Z', now).state, 'SOON')
  assert.equal(deadlineState('2026-12-20T09:00:00Z', now).state, 'OPEN')
  assert.equal(deadlineState('not a date', now).state, 'UNKNOWN')
  assert.deepEqual(remainingLabel(30), { key: '{count} hours left', params: { count: 30 } })
  assert.equal(remainingLabel(-1), null)
  const columns = boardColumns([{ status: 'ISSUED', rfqId: 'a' }, { status: 'DRAFT', rfqId: 'b' }, { status: 'ISSUED', rfqId: 'c' }])
  assert.deepEqual(columns.map(([status, rows]) => [status, rows.map(row => row.rfqId)]), [['DRAFT', ['b']], ['ISSUED', ['a', 'c']], ['CANCELLED', []]])
})

test('experience routes select architectural screens and leave other paths to the shared screens', () => {
  assert.deepEqual(procurementScreen('/dashboard'), { screen: 'dashboard' })
  assert.deepEqual(procurementScreen(`/projects/${id(1)}/rfqs`), { screen: 'rfqs', projectId: id(1) })
  assert.deepEqual(procurementScreen(`/projects/${id(1)}/rfqs/new`), { screen: 'builder', projectId: id(1) })
  assert.deepEqual(procurementScreen(`/rfqs/${id(2)}/edit`), { screen: 'builder', rfqId: id(2) })
  assert.deepEqual(procurementScreen(`/rfqs/${id(2)}/quotation-comparison`), { screen: 'comparison', rfqId: id(2) })
  assert.deepEqual(procurementScreen(`/rfqs/${id(2)}/purchase-orders/new/${id(3)}`), { screen: 'order', rfqId: id(2), quotationId: id(3) })
  assert.deepEqual(procurementScreen(`/supplier-catalog/${id(4)}`), { screen: 'suppliers', supplierId: id(4) })
  for (const path of ['/purchase-orders', `/quotations/${id(5)}`, `/rfqs/${id(2)}/quotations`, '/messages', '/', '/supplier-catalog/manage', '/admin'])
    assert.equal(procurementScreen(path), null, path)
  assert.deepEqual(supplierScreen('/supplier-catalog/manage'), { screen: 'profile' })
  assert.deepEqual(supplierScreen('/supplier-catalog/listings'), { screen: 'listings' })
  assert.deepEqual(supplierScreen(`/supplier/rfqs/${id(6)}/quotations`), { screen: 'quotation', rfqId: id(6) })
  assert.deepEqual(supplierScreen(`/supplier/purchase-orders/${id(7)}/deliveries`), { screen: 'fulfillment', orderId: id(7) })
  assert.deepEqual(supplierScreen(`/supplier/deliveries/${id(8)}`), { screen: 'shipments', deliveryId: id(8) })
  for (const path of ['/supplier/purchase-orders', `/supplier/purchase-orders/${id(7)}`, '/supplier-catalog', '/catalog', `/rfqs/${id(2)}`])
    assert.equal(supplierScreen(path), null, path)
})
