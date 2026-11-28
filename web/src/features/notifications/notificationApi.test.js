import assert from 'node:assert/strict'
import { test } from 'node:test'
import { createNotificationApi, destinationPath } from './notificationApi.js'

const id = '019a2f32-1234-7000-8000-000000000950'

test('accept only typed destinations with safe identifiers', () => {
  assert.equal(destinationPath({ resourceType: 'DELIVERY', resourceId: id, supplier: true }), '/supplier/deliveries/' + id)
  assert.throws(() => destinationPath({ resourceType: 'URL', resourceId: id, supplier: true }), /invalid response/)
  assert.throws(() => destinationPath({ resourceType: 'RFQ', resourceId: '//example.test', supplier: true }), /invalid response/)
})

test('inbox API sends an authenticated mark-read with no spoofable fields', async () => {
  const api = createNotificationApi(async (path, options) => {
    assert.equal(path, '/notifications/' + id + '/mark-read')
    assert.equal(options.method, 'POST')
    assert.equal(options.body, undefined)
    return { data: null }
  })
  await api.markRead(id)
})
