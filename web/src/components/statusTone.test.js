import assert from 'node:assert/strict'
import test from 'node:test'
import { emptyIllustration, statusTone } from './statusTone.js'

test('workflow statuses map to consistent badge tones', () => {
  for (const code of ['ACTIVE', 'APPROVED', 'ISSUED', 'DELIVERED', 'COMPLETED']) assert.equal(statusTone(code), 'success', code)
  for (const code of ['IN_PROGRESS', 'DISPATCHED', 'INVITED']) assert.equal(statusTone(code), 'info', code)
  for (const code of ['PENDING', 'PENDING_APPROVAL', 'MODIFICATION_REQUESTED']) assert.equal(statusTone(code), 'warning', code)
  for (const code of ['REJECTED', 'CANCELLED', 'REVOKED']) assert.equal(statusTone(code), 'danger', code)
})

test('draft, not-started and unknown statuses fall back to a neutral tone', () => {
  for (const code of ['DRAFT', 'NOT_STARTED', 'PREPARING', 'SOMETHING_NEW', undefined, null]) assert.equal(statusTone(code), 'neutral')
})

test('empty-state variants resolve to a known illustration and unknown variants use the default', () => {
  assert.equal(emptyIllustration('inbox'), 'empty-inbox.svg')
  assert.equal(emptyIllustration('delivery'), 'empty-delivery.svg')
  assert.equal(emptyIllustration('search'), 'empty-search.svg')
  assert.equal(emptyIllustration('unknown'), 'empty-records.svg')
})
