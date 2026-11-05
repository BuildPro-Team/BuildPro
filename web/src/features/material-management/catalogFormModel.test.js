import assert from 'node:assert/strict'
import test from 'node:test'
import { CatalogValidationError } from './catalogValidation.js'
import { categoryPatchPayload, materialPatchPayload } from './catalogFormModel.js'

const categoryId = '0199f2cf-5a5a-7abc-8def-0123456789ab'
const current = { materialCategoryId: categoryId, name: 'Steel', defaultUnit: 'kg', specification: 'ASTM' }

test('category PATCH contains only a normalized dirty field', () => {
  assert.deepEqual(categoryPatchPayload({ name: ' Aggregate ' }, { name: 'Stone' }), { name: 'Aggregate' })
  assert.throws(() => categoryPatchPayload({ name: ' Stone ' }, { name: 'Stone' }), CatalogValidationError)
})

test('material PATCH includes only changed fields', () => {
  assert.deepEqual(materialPatchPayload({ ...current, name: ' Rebar ' }, current), { name: 'Rebar' })
})

test('clearing a specification produces explicit null and a no-op is rejected', () => {
  assert.deepEqual(materialPatchPayload({ ...current, specification: '   ' }, current), { specification: null })
  assert.throws(() => materialPatchPayload(current, current), CatalogValidationError)
})
