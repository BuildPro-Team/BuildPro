import assert from 'node:assert/strict'
import test from 'node:test'
import {
  archiveCounts, builderPlan, duplicateMaterials, evaluateReceipt, executionFocus, fromMilli, isEngineerExperience, isOverdue,
  rebaseRequestDraft, requestDraftLine,
  materialVisual, requestSections, shipmentGroups, taskScope, toMilli, utcToday,
} from './siteModel.js'

test('the Site Engineer workspace applies only to engineer-only organization sessions', () => {
  assert.equal(isEngineerExperience({ organizationId: 'o', roles: ['SITE_ENGINEER'] }), true)
  assert.equal(isEngineerExperience({ organizationId: 'o', roles: ['SITE_ENGINEER', 'MANAGER'] }), false)
  assert.equal(isEngineerExperience({ organizationId: null, roles: ['SITE_ENGINEER'] }), false)
  assert.equal(isEngineerExperience({ organizationId: 'o', roles: ['PROCUREMENT_OFFICER'] }), false)
})

test('overdue uses the UTC calendar date and never flags completed tasks', () => {
  assert.equal(utcToday(new Date('2026-12-09T23:30:00-05:00')), '2026-12-10')
  assert.equal(isOverdue({ status: 'IN_PROGRESS', dueDate: '2026-12-09' }, '2026-12-10'), true)
  assert.equal(isOverdue({ status: 'COMPLETED', dueDate: '2026-12-01' }, '2026-12-10'), false)
  assert.equal(isOverdue({ status: 'NOT_STARTED', dueDate: null }, '2026-12-10'), false)
})

test('execution focus lists only my operable unfinished tasks, overdue and in-progress first', () => {
  const me = 'AAAA'
  const tasks = [
    { taskId: '1', title: 'b', status: 'NOT_STARTED', dueDate: '2026-12-20', assignedToUserId: 'aaaa', canOperate: true },
    { taskId: '2', title: 'a', status: 'IN_PROGRESS', dueDate: '2026-12-01', assignedToUserId: 'aaaa', canOperate: true },
    { taskId: '3', title: 'c', status: 'COMPLETED', dueDate: '2026-12-01', assignedToUserId: 'aaaa', canOperate: true },
    { taskId: '4', title: 'd', status: 'NOT_STARTED', dueDate: '2026-12-01', assignedToUserId: 'bbbb', canOperate: false },
  ]
  assert.deepEqual(executionFocus(tasks, me, '2026-12-10').map(task => task.taskId), ['2', '1'])
  assert.deepEqual(taskScope(tasks, 'MINE', me).map(task => task.taskId), ['1', '2', '3'])
  assert.equal(taskScope(tasks, 'ALL', me).length, 4)
})

test('request sections separate my returned and draft requests from read-only peer and decided records', () => {
  const rows = [
    { materialRequestId: 'r1', status: 'MODIFICATION_REQUESTED', requestedByUserId: 'me' },
    { materialRequestId: 'r2', status: 'MODIFICATION_REQUESTED', requestedByUserId: 'peer' },
    { materialRequestId: 'r3', status: 'DRAFT', requestedByUserId: 'ME' },
    { materialRequestId: 'r4', status: 'APPROVED', requestedByUserId: 'me' },
    { materialRequestId: 'r5', status: 'PENDING_APPROVAL', requestedByUserId: 'me' },
  ]
  const sections = requestSections(rows, 'me')
  assert.deepEqual(sections.attention.map(row => row.materialRequestId), ['r1'])
  assert.deepEqual(sections.preparation.map(row => row.materialRequestId), ['r3'])
  assert.deepEqual(sections.archive.map(row => [row.materialRequestId, row.status, row.category]),
    [['r2', 'MODIFICATION_REQUESTED', 'PEER_RETURNED'], ['r4', 'APPROVED', 'APPROVED'], ['r5', 'PENDING_APPROVAL', 'PENDING_APPROVAL']])
  assert.deepEqual(archiveCounts(sections.archive), { ALL: 3, PEER_RETURNED: 1, APPROVED: 1, PENDING_APPROVAL: 1 })
})

test('shipments group into receipt pending, receipt complete and upcoming', () => {
  const groups = shipmentGroups([
    { deliveryId: 'a', status: 'DELIVERED', itemCount: 3, confirmedCount: 1 },
    { deliveryId: 'b', status: 'DELIVERED', itemCount: 2, confirmedCount: 2 },
    { deliveryId: 'c', status: 'DISPATCHED', itemCount: 1, confirmedCount: 0 },
    { deliveryId: 'd', status: 'PREPARING', itemCount: 1, confirmedCount: 0 },
  ])
  assert.deepEqual(Object.fromEntries(Object.entries(groups).map(([key, rows]) => [key, rows.map(row => row.deliveryId)])),
    { pending: ['a'], complete: ['b'], upcoming: ['c', 'd'] })
})

test('quantities use the exact 15.3 grammar without rounding', () => {
  assert.equal(toMilli('3.5'), 3500n)
  assert.equal(toMilli('0'), 0n)
  assert.equal(toMilli('1.2345'), null, 'unsupported precision is rejected, not rounded')
  assert.equal(toMilli('-1'), null)
  assert.equal(toMilli('1e3'), null)
  assert.equal(fromMilli(3500n), '3.5')
  assert.equal(fromMilli(1n), '0.001')
})

test('receipt reconciliation mirrors the server rule including excess and shortage', () => {
  // Contract example: ordered 4, shipped 3, received 3.5, accepted 2 → excess 0.5 and 1 explained manually.
  const excess = evaluateReceipt({ shipped: '3', remaining: '4', received: '3.5', accepted: '2', manual: [{ type: 'DAMAGED', quantity: '1' }] })
  assert.equal(excess.ready, true); assert.equal(excess.excess, '0.5'); assert.equal(excess.shortage, null); assert.equal(excess.unaccepted, '1')
  const unexplained = evaluateReceipt({ shipped: '3', remaining: '4', received: '3.5', accepted: '2' })
  assert.equal(unexplained.ready, false)
  assert.match(unexplained.errors.join(' '), /explain exactly/)
  const shortage = evaluateReceipt({ shipped: '10', remaining: '10', received: '8', accepted: '8' })
  assert.equal(shortage.ready, true); assert.equal(shortage.shortage, '2')
  const tooMuch = evaluateReceipt({ shipped: '10', remaining: '10', received: '8', accepted: '9' })
  assert.equal(tooMuch.ready, false)
  assert.equal(evaluateReceipt({ shipped: '1', remaining: '1', received: '1.0001', accepted: '1' }).ready, false)
  const duplicate = evaluateReceipt({ shipped: '5', remaining: '5', received: '5', accepted: '3', manual: [{ type: 'DAMAGED', quantity: '1' }, { type: 'DAMAGED', quantity: '1' }] })
  assert.equal(duplicate.ready, false)
})

test('zero remaining order demand is respected and never replaced by the shipped quantity', () => {
  const zero = evaluateReceipt({ shipped: '5', remaining: '0', received: '5', accepted: '5' })
  assert.equal(zero.ready, false)
  assert.equal(zero.acceptCap, '0')
  assert.match(zero.errors.join(' '), /remaining order/)
  const rejectAll = evaluateReceipt({ shipped: '5', remaining: '0', received: '5', accepted: '0', manual: [{ type: 'REJECTED', quantity: '5' }] })
  assert.equal(rejectAll.ready, true)
})

test('builder plan persists removals, changes, additions and header edits in order; duplicates are detected', () => {
  const saved = { status: 'DRAFT', requiredDate: null, taskId: null, items: [
    { materialRequestItemId: 'i1', materialId: 'm1', requestedQuantity: '10.000', specification: null },
    { materialRequestItemId: 'i2', materialId: 'm2', requestedQuantity: '5', specification: 'x' }] }
  const draft = { requiredDate: '2026-12-20', taskId: 't1', lines: [
    { itemId: 'i1', materialId: 'm1', quantity: '10', specification: '' },
    { itemId: null, materialId: 'm3', quantity: '2', specification: '' }] }
  assert.deepEqual(builderPlan(saved, draft).map(step => step.kind), ['remove', 'add', 'date', 'task'])
  assert.deepEqual(builderPlan({ ...saved, status: 'MODIFICATION_REQUESTED' }, draft).map(step => step.kind), ['remove', 'add', 'date'], 'the task link is locked after submission')
  assert.deepEqual(duplicateMaterials([{ materialId: 'a' }, { materialId: 'b' }, { materialId: 'a' }]), ['a'])
})

test('retry after an unacknowledged add reuses the saved line and preserves concurrent additions', () => {
  const previous = { status: 'DRAFT', items: [] }
  const added = { materialRequestItemId: 'committed', materialId: 'm1', requestedQuantity: '2.000', specification: null }
  const concurrent = { materialRequestItemId: 'other', materialId: 'm2', requestedQuantity: '4', specification: null }
  const latest = { ...previous, items: [added, concurrent] }
  const draft = { requiredDate: '', taskId: '', lines: [{ ...requestDraftLine(added), itemId: null, quantity: '2' }] }
  const rebased = rebaseRequestDraft(previous, latest, draft)
  assert.deepEqual(rebased.lines.map(line => line.itemId), ['committed', 'other'])
  assert.deepEqual(builderPlan(latest, rebased), [])
})

test('rebasing honors concurrent removals and preserves edits to the same line on either side', () => {
  const item = { materialRequestItemId: 'one', materialId: 'm1', requestedQuantity: '1', specification: null }
  const removed = { materialRequestItemId: 'two', materialId: 'm2', requestedQuantity: '2', specification: null }
  const previous = { status: 'DRAFT', items: [item, removed] }
  const latest = { ...previous, requiredDate: '2026-12-21', items: [{ ...item, specification: 'Updated remotely' }] }
  const draft = { requiredDate: '', taskId: '', lines: [{ ...requestDraftLine(item), quantity: '3' }, requestDraftLine(removed)] }
  const rebased = rebaseRequestDraft(previous, latest, draft)
  assert.equal(rebased.requiredDate, latest.requiredDate)
  assert.equal(rebased.lines[0].specification, 'Updated remotely')
  const plan = builderPlan(latest, rebased)
  assert.deepEqual(plan.map(step => step.kind), ['change'])
  assert.deepEqual(plan[0].changes, { requestedQuantity: '3' })
})

test('material visuals map known categories and fall back to no photograph for unknown materials', () => {
  assert.deepEqual(materialVisual('Reinforcement Steel', 'Deformed Rebar B500B'), { set: 'material', name: 'steelRebar' })
  assert.deepEqual(materialVisual('Concrete & Cement'), { set: 'material', name: 'concrete' })
  assert.deepEqual(materialVisual('Architectural Glazing'), { set: 'material', name: 'glass' })
  assert.deepEqual(materialVisual('Construction drawings'), { set: 'photo', name: 'roleSiteEngineer' })
  assert.deepEqual(materialVisual('Electrical', 'PVC conduit'), { set: 'photo', name: 'roleProcurement' })
  assert.equal(materialVisual('Specialist fixtures', 'Acoustic panel'), null)
})
