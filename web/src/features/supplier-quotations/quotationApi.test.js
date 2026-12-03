import assert from 'node:assert/strict'
import test from 'node:test'
import { createQuotationApi } from './quotationApi.js'

const rfqId = '019a2f32-1234-7000-8000-000000000001'
const quotationId = '019a2f32-1234-7000-8000-000000000002'
const etag = `"quote-v1.${'0'.repeat(64)}"`

test('quotation draft sends exact decimal strings and requires a strong conditional write', async () => {
  const calls = []
  const api = createQuotationApi(async (path, options) => {
    calls.push({ path, options })
    return { data: { rfqId, quotationId, status: 'DRAFT', items: [], canEdit: true, canSubmit: false }, etag }
  })
  const body = { currencyCode: 'JOD', items: [{ rfqItemId: rfqId, offeredQuantity: '999999999999999.999', unitPrice: '0.0001' }] }
  await api.replace(quotationId, rfqId, body, etag)
  assert.equal(calls[0].path, '/supplier/quotations/' + quotationId)
  assert.equal(calls[0].options.ifMatch, etag)
  assert.equal(calls[0].options.method, 'PUT')
  assert.deepEqual(calls[0].options.body, body)
  await assert.rejects(api.submit(quotationId, rfqId, '*'), { status: 428 })
  assert.equal(calls.length, 1)
})
