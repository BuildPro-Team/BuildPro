import assert from 'node:assert/strict'
import test from 'node:test'
import { buyerQuotationPath, supplierQuotationPath } from './navigation.js'

const id = '0190f4a2-1b2c-7d3e-8f40-123456789abc'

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
