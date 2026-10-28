import assert from 'node:assert/strict'
import test from 'node:test'

import { isStrongCatalogEtag } from './catalog-live-contract.js'

const digest = 'A'.repeat(43)

test('accepts exact strong resource-specific Material Catalog ETags', () => {
  assert.equal(isStrongCatalogEtag(`"m-v1.${digest}"`, 'm-v1'), true)
  assert.equal(isStrongCatalogEtag(`"mc-v1.${digest}"`, 'mc-v1'), true)
  assert.equal(isStrongCatalogEtag(`"m-v1.${digest}"`, 'mc-v1'), false)
  assert.equal(isStrongCatalogEtag(`"mc-v1.${digest}"`, 'm-v1'), false)
})

test('rejects weak, wildcard, missing, unquoted and malformed ETags', () => {
  for (const value of [
    undefined,
    null,
    '',
    '*',
    `W/"m-v1.${digest}"`,
    `m-v1.${digest}`,
    `"m-v1.${'A'.repeat(42)}"`,
    `"m-v1.${'A'.repeat(44)}"`,
    `"m-v1.${'A'.repeat(42)}+"`,
    `"m-v2.${digest}"`,
    `"m-v1.${digest}", "m-v1.${digest}"`,
  ]) {
    assert.equal(isStrongCatalogEtag(value, 'm-v1'), false)
  }
  assert.equal(isStrongCatalogEtag(`"m-v1.${digest}"`, 'unknown'), false)
})
