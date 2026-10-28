import assert from 'node:assert/strict'
import test from 'node:test'

import { CatalogApiError } from './catalogApi.js'
import { canBrowseCatalog, catalogErrorState, pageRange } from './catalogViewModel.js'

test('SEC-08 catalog navigation is available only to eligible read roles', () => {
  for (const role of ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']) {
    assert.equal(canBrowseCatalog([role]), true)
  }
  assert.equal(canBrowseCatalog(['SYSTEM_ADMINISTRATOR']), false)
  assert.equal(canBrowseCatalog([]), false)
  assert.equal(canBrowseCatalog(['SYSTEM_ADMINISTRATOR', 'MANAGER']), true)
})

test('catalog errors map to safe and distinct UI states', () => {
  assert.equal(catalogErrorState(new CatalogApiError({ message: 'private', status: 401 })).kind, 'session')
  assert.equal(catalogErrorState(new CatalogApiError({ message: 'private', status: 403 })).kind, 'denied')
  assert.equal(catalogErrorState(new CatalogApiError({ message: 'private', status: 503 })).kind, 'unavailable')
  assert.equal(catalogErrorState(new CatalogApiError({ message: 'private', code: 'INVALID_RESPONSE' })).kind, 'invalid')
  assert.equal(catalogErrorState(new Error('private')).message.includes('private'), false)
})

test('page range remains usable for an empty result page', () => {
  assert.deepEqual(pageRange({ number: 1, totalPages: 0 }), { current: 1, total: 1 })
  assert.deepEqual(pageRange({ number: 2, totalPages: 4 }), { current: 2, total: 4 })
})
