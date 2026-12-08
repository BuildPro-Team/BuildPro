import assert from 'node:assert/strict'
import test from 'node:test'
import { deliveryTimeline } from './deliveryTimeline.js'

const states = steps => steps.map(step => step.state)

test('a preparing shipment is on its first step with nothing else reached', () => {
  assert.deepEqual(states(deliveryTimeline({ status: 'PREPARING', itemCount: 2, confirmedCount: 0 })), ['current', 'upcoming', 'upcoming', 'upcoming'])
})

test('a dispatched shipment shows its dispatch time and has not been delivered', () => {
  const steps = deliveryTimeline({ status: 'DISPATCHED', dispatchedAt: '2026-12-01T08:00:00Z', itemCount: 2, confirmedCount: 0 })
  assert.deepEqual(states(steps), ['done', 'current', 'upcoming', 'upcoming'])
  assert.equal(steps[1].at, '2026-12-01T08:00:00Z')
})

test('a delivered shipment waits for on-site receipt until every line is confirmed', () => {
  const partial = deliveryTimeline({ status: 'DELIVERED', deliveredAt: '2026-12-02T10:00:00Z', itemCount: 3, confirmedCount: 1 })
  assert.deepEqual(states(partial), ['done', 'done', 'done', 'current'])
  assert.deepEqual(partial[3].progress, { received: 1, total: 3 })
  assert.deepEqual(states(deliveryTimeline({ status: 'DELIVERED', itemCount: 3, confirmedCount: 3 })), ['done', 'done', 'done', 'done'])
})

test('unknown statuses render no timeline instead of guessing', () => {
  assert.equal(deliveryTimeline({ status: 'LOST' }), null)
  assert.equal(deliveryTimeline(null), null)
})
