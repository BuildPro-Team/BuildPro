import assert from 'node:assert/strict'
import test from 'node:test'
import { nextTabIndex } from './tabKeys.js'

test('arrow keys move and wrap in left-to-right order', () => {
  assert.equal(nextTabIndex('ArrowRight', 0, 2), 1)
  assert.equal(nextTabIndex('ArrowRight', 1, 2), 0)
  assert.equal(nextTabIndex('ArrowLeft', 0, 2), 1)
})

test('arrow keys follow the reading direction in right-to-left layouts', () => {
  assert.equal(nextTabIndex('ArrowLeft', 0, 3, true), 1)
  assert.equal(nextTabIndex('ArrowRight', 0, 3, true), 2)
})

test('Home and End jump to the first and last tab; other keys are ignored', () => {
  assert.equal(nextTabIndex('Home', 2, 3), 0)
  assert.equal(nextTabIndex('End', 0, 3), 2)
  assert.equal(nextTabIndex('Enter', 0, 3), null)
  assert.equal(nextTabIndex('ArrowRight', 0, 0), null)
})
