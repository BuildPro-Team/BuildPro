import assert from 'node:assert/strict'
import test from 'node:test'
import { buyerQuotationPath, privatePath, projectArea, supplierQuotationPath } from './navigation.js'
import { projectFromPath } from './projectContext.js'

const id = '0190f4a2-1b2c-7d3e-8f40-123456789abc'

test('project areas resolve Team, Tasks, Material Requests, Approvals and RFQs and survive refresh as private paths', () => {
  assert.deepEqual(projectArea(`/projects/${id}/team`), { projectId: id, area: 'team', requestId: undefined })
  assert.deepEqual(projectArea(`/projects/${id}/approvals/${id}`), { projectId: id, area: 'approvals', requestId: id })
  assert.equal(projectArea(`/projects/${id}/tasks/${id}`), null, 'only the Approval Center accepts a nested request')
  assert.equal(projectArea(`/projects/${id}/unknown`), null)
  assert.equal(privatePath(`/projects/${id}/approvals`), true)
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
