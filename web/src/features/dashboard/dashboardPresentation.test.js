import assert from 'node:assert/strict'
import test from 'node:test'
import { countsOf, firstName, getManagerLayout, greetingKey, hasTaskCounts, managerLayouts, setManagerLayout, taskStateKeys } from './dashboardPresentation.js'

test('the greeting follows the viewer’s local time of day', () => {
  const at = hour => new Date(2026, 11, 9, hour, 30)
  assert.equal(greetingKey(at(5)), 'Good morning, {name}')
  assert.equal(greetingKey(at(11)), 'Good morning, {name}')
  assert.equal(greetingKey(at(12)), 'Good afternoon, {name}')
  assert.equal(greetingKey(at(17)), 'Good afternoon, {name}')
  assert.equal(greetingKey(at(18)), 'Good evening, {name}')
  assert.equal(greetingKey(at(2)), 'Good evening, {name}')
})

test('the greeting uses the first given name and tolerates empty names', () => {
  assert.equal(firstName('  Lina   Haddad '), 'Lina')
  assert.equal(firstName('Omar'), 'Omar')
  assert.equal(firstName(''), '')
  assert.equal(firstName(undefined), '')
})

test('the Executive Dashboard is the default Manager layout and only known layouts are accepted', () => {
  assert.deepEqual(managerLayouts, ['executive', 'command', 'site'])
  assert.equal(getManagerLayout(), 'executive')
  setManagerLayout('site')
  assert.equal(getManagerLayout(), 'site')
  setManagerLayout('unsupported')
  assert.equal(getManagerLayout(), 'site')
  setManagerLayout('executive')
})

test('task operations need every lifecycle count; overdue is not a lifecycle state', () => {
  const metrics = [{ key: 'tasksNotStarted', count: 4 }, { key: 'tasksInProgress', count: 3 }, { key: 'tasksCompleted', count: 2 }, { key: 'overdueTasks', count: 3 }]
  assert.equal(hasTaskCounts(countsOf(metrics)), true)
  assert.equal(hasTaskCounts(countsOf(metrics.slice(1))), false)
  assert.ok(!taskStateKeys.some(([key]) => key === 'overdueTasks'))
})
