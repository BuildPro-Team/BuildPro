import assert from 'node:assert/strict'
import test from 'node:test'
import { createRfqApi } from './rfqApi.js'

const rfqId = '019a2f32-1234-7000-8000-000000000001'
const projectId = '019a2f32-1234-7000-8000-000000000002'
const etag = `"rfq-v1.${'1'.repeat(64)}"`

test('RFQ adapter uses a strong If-Match and keeps source quantities as strings', async () => {
  const request = []
  const data = {
    rfqId, projectId, title: 'Cement', status: 'DRAFT', currencyCode: 'ILS', submissionDeadline: '2026-12-01T13:00:00Z',
    items: [], sources: [], suppliers: [], canEdit: true, canIssue: false, canCancel: true,
  }
  const api = createRfqApi(async (path, options) => { request.push({ path, options }); return { data, etag } })
  const source = { materialRequestItemId: rfqId, allocatedQuantity: '2.500' }
  await api.replace(rfqId, { sources: [source] }, etag)
  assert.equal(request[0].path, '/rfqs/' + rfqId)
  assert.equal(request[0].options.method, 'PUT')
  assert.equal(request[0].options.ifMatch, etag)
  assert.equal(request[0].options.body.sources[0].allocatedQuantity, '2.500')
  await assert.rejects(api.transition(rfqId, 'cancel', '*'), { status: 428 })
  assert.equal(request.length, 1)
})
