import assert from 'node:assert/strict'
import test from 'node:test'
import { buyerQuotationPath, privatePath, projectArea, supplierQuotationPath } from './navigation.js'
import { projectFromPath } from './projectContext.js'

const id = '0190f4a2-1b2c-7d3e-8f40-123456789abc'

test('Project subroutes resolve to the correct private area', () => {
  for (const area of ['team', 'tasks', 'material-requests', 'approvals', 'rfqs']) {
    const path = `/projects/${id}/${area}`
    assert.deepEqual(projectArea(path), { projectId: id, area, requestId: undefined })
    assert.equal(privatePath(path), true)
  }

  const requestId = '0190f4a2-1b2c-7d3e-8f40-123456789abd'
  assert.deepEqual(projectArea(`/projects/${id.toUpperCase()}/approvals/${requestId.toUpperCase()}`),
    { projectId: id, area: 'approvals', requestId })
  assert.equal(projectArea(`/projects/${id}/tasks/${requestId}`), null)
  assert.equal(projectArea(`/projects/${id}/unknown`), null)
  assert.equal(projectFromPath(`/projects/${id.toUpperCase()}/tasks`), id)
  assert.equal(projectFromPath('/purchase-orders'), null)
})

test('buyer quotation routes belong to the Project area', () => {
  assert.equal(buyerQuotationPath(`/rfqs/${id}/quotations`), true)
  assert.equal(buyerQuotationPath(`/quotations/${id}`), true)
  assert.equal(buyerQuotationPath(`/supplier/rfqs/${id}/quotations`), false)
})

test('supplier quotation workspace belongs to RFQ Invitations only', () => {
  assert.equal(supplierQuotationPath(`/supplier/rfqs/${id}/quotations`), true)
  assert.equal(supplierQuotationPath(`/rfqs/${id}/quotations`), false)
  assert.equal(supplierQuotationPath(`/quotations/${id}`), false)
  assert.equal(supplierQuotationPath('/supplier/rfqs'), false)
})
