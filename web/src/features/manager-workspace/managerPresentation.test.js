import assert from 'node:assert/strict'
import test from 'node:test'
import {
  averageLeadDays, canSelectRecipient, chronologicalDays, compareDecimal, dayBucket, derivedFulfillment, filterMembers, filterTasks,
  formatDecimal, formatMoney, groupByDay, groupConversations, groupTasks, initials, isManager, isManagerOversight, isOverdue, lineCoverage,
  localToday, multiplyDecimal, offerScope, offerTotal, percentOf, roleDistribution, searchConversations, sumDecimals,
} from './managerPresentation.js'

const member = (userId, fullName, buyerRoles) => ({ userId, fullName, buyerRoles })

test('Manager experience follows the role and keeps commercial work with Procurement when both roles are held', () => {
  assert.equal(isManager({ organizationId: 'o', roles: ['MANAGER'] }), true)
  assert.equal(isManager({ organizationId: null, roles: ['MANAGER'] }), false, 'no tenant access without an organization')
  assert.equal(isManager({ organizationId: 'o', roles: ['SYSTEM_ADMINISTRATOR'] }), false)
  assert.equal(isManagerOversight({ organizationId: 'o', roles: ['MANAGER', 'PROCUREMENT_OFFICER'] }), false)
  assert.equal(isManagerOversight({ organizationId: 'o', roles: ['MANAGER', 'SITE_ENGINEER'] }), false, 'receiving stays available to engineers')
  assert.equal(isManagerOversight({ organizationId: 'o', roles: ['MANAGER'] }), true)
})

test('member directory counts actual roles and filters by role and name or identifier', () => {
  const members = [member('a1', 'Lina Haddad', ['MANAGER']), member('b2', 'Omar Saleh', ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']), member('c3', 'Rana Aziz', ['SITE_ENGINEER'])]
  assert.deepEqual(roleDistribution(members), { MANAGER: 1, SITE_ENGINEER: 2, PROCUREMENT_OFFICER: 1 })
  assert.deepEqual(filterMembers(members, { role: 'SITE_ENGINEER' }).map(row => row.userId), ['b2', 'c3'])
  assert.deepEqual(filterMembers(members, { search: 'lina' }).map(row => row.userId), ['a1'])
  assert.deepEqual(filterMembers(members, { search: 'c3' }).map(row => row.userId), ['c3'])
  assert.equal(initials('Lina  Haddad'), 'LH')
  assert.equal(initials(''), '·')
})

test('tasks are grouped by lifecycle column, filtered by assignment and flagged overdue only while unfinished', () => {
  const tasks = [
    { taskId: '1', status: 'NOT_STARTED', assignedToUserId: null, dueDate: '2026-12-01' },
    { taskId: '2', status: 'IN_PROGRESS', assignedToUserId: 'e1', dueDate: '2026-12-20' },
    { taskId: '3', status: 'COMPLETED', assignedToUserId: 'e1', dueDate: '2026-11-01' },
  ]
  assert.deepEqual(Object.fromEntries(Object.entries(groupTasks(tasks)).map(([key, rows]) => [key, rows.map(row => row.taskId)])),
    { NOT_STARTED: ['1'], IN_PROGRESS: ['2'], COMPLETED: ['3'] })
  assert.deepEqual(filterTasks(tasks, 'UNASSIGNED').map(row => row.taskId), ['1'])
  assert.deepEqual(filterTasks(tasks, 'e1').map(row => row.taskId), ['2', '3'])
  assert.equal(isOverdue(tasks[0], '2026-12-09'), true)
  assert.equal(isOverdue(tasks[2], '2026-12-09'), false, 'completed tasks are never overdue')
  assert.equal(localToday(new Date(2026, 0, 5)), '2026-01-05')
})

test('decimal arithmetic is exact for API quantity and price strings', () => {
  assert.equal(multiplyDecimal('120', '740.00'), '88800')
  assert.equal(multiplyDecimal('0.1', '0.2'), '0.02')
  assert.equal(sumDecimals(['88800', '100300.5', '0.125']), '189100.625')
  assert.equal(compareDecimal('10.50', '10.5'), 0)
  assert.equal(compareDecimal('9.999', '10'), -1)
  assert.equal(multiplyDecimal('1e3', '2'), null, 'exponents are rejected rather than guessed')
  assert.equal(formatDecimal('1234567.5', { minFraction: 2 }), '1,234,567.50')
  assert.equal(formatMoney('269450', 'USD'), 'USD 269,450.00')
  assert.equal(formatMoney(null, 'USD'), '—')
})

test('offer scope distinguishes full-scope offers from partial ones and totals only quoted lines', () => {
  const demand = [{ rfqItemId: 'r1', requestedQuantity: '150' }, { rfqItemId: 'r2', requestedQuantity: '85' }]
  const full = { items: [{ rfqItemId: 'r1', offeredQuantity: '150', unitPrice: '740', estimatedDeliveryDays: 7 }, { rfqItemId: 'r2', offeredQuantity: '85', unitPrice: '1180', estimatedDeliveryDays: 12 }] }
  const shortQuantity = { items: [{ rfqItemId: 'r1', offeredQuantity: '120', unitPrice: '725' }, { rfqItemId: 'r2', offeredQuantity: '85', unitPrice: '1210' }] }
  const missingLine = { items: [{ rfqItemId: 'r1', offeredQuantity: '150', unitPrice: '755', estimatedDeliveryDays: null }] }
  assert.deepEqual(offerScope(full, demand), { full: true, quotedLines: 2, totalLines: 2 })
  assert.deepEqual(offerScope(shortQuantity, demand), { full: false, quotedLines: 2, totalLines: 2 })
  assert.deepEqual(offerScope(missingLine, demand), { full: false, quotedLines: 1, totalLines: 2 })
  assert.equal(offerTotal(full.items), '211300')
  assert.equal(averageLeadDays(full.items), 9.5)
  assert.equal(averageLeadDays(missingLine.items), null)
  assert.equal(lineCoverage(null, '10'), 'none')
  assert.equal(lineCoverage('5', '10'), 'partial')
  assert.equal(lineCoverage('10.000', '10'), 'full')
})

test('fulfillment is derived from accepted quantities and is independent of persisted status', () => {
  assert.equal(derivedFulfillment([{ orderedQuantity: '10', acceptedQuantity: '0' }]), 'AWAITING')
  assert.equal(derivedFulfillment([{ orderedQuantity: '10', acceptedQuantity: '4' }, { orderedQuantity: '5', acceptedQuantity: '0' }]), 'PARTIAL')
  assert.equal(derivedFulfillment([{ orderedQuantity: '10', acceptedQuantity: '10.000' }]), 'FULFILLED')
  assert.equal(derivedFulfillment([]), 'UNKNOWN')
  assert.equal(percentOf('38', '40'), 95)
  assert.equal(percentOf('5', '0'), 0)
})

test('conversations group by context and search the loaded page by title or participant', () => {
  const rows = [
    { context: { contextType: 'PO', title: 'PO-1' }, participants: [{ fullName: 'Rami' }] },
    { context: { contextType: 'PROJECT', title: 'Tower' }, participants: [{ fullName: 'Lina' }] },
  ]
  assert.deepEqual(groupConversations(rows).map(([type]) => type), ['PROJECT', 'PO'])
  assert.equal(searchConversations(rows, 'rami').length, 1)
  assert.equal(searchConversations(rows, '  ').length, 2)
})

test('notifications and messages are bucketed by calendar day', () => {
  const now = new Date(2026, 11, 9, 12)
  assert.equal(dayBucket(new Date(2026, 11, 9, 1).toISOString(), now), 'TODAY')
  assert.equal(dayBucket(new Date(2026, 11, 8, 23).toISOString(), now), 'YESTERDAY')
  assert.equal(dayBucket(new Date(2026, 11, 4).toISOString(), now), 'THIS_WEEK')
  assert.equal(dayBucket(new Date(2026, 10, 1).toISOString(), now), 'EARLIER')
  const grouped = groupByDay([{ createdAt: new Date(2026, 10, 1).toISOString() }, { createdAt: new Date(2026, 11, 9).toISOString() }], 'createdAt', now)
  assert.deepEqual(grouped.map(([bucket]) => bucket), ['TODAY', 'EARLIER'])
  const days = chronologicalDays([{ messageId: 'b', sentAt: new Date(2026, 11, 9, 9).toISOString() }, { messageId: 'a', sentAt: new Date(2026, 11, 8, 9).toISOString() }])
  assert.deepEqual(days.map(day => day.messages.map(message => message.messageId)), [['a'], ['b']])
})

test('recipient selection allows up to seven others from at most one supplier organization', () => {
  const internal = index => ({ userId: 'u' + index, supplierOrganizationId: null })
  const supplierA = { userId: 's1', supplierOrganizationId: 'A' }
  const supplierB = { userId: 's2', supplierOrganizationId: 'B' }
  assert.equal(canSelectRecipient([supplierA], supplierB), false)
  assert.equal(canSelectRecipient([supplierA], internal(1)), true)
  assert.equal(canSelectRecipient(Array.from({ length: 7 }, (_, index) => internal(index)), internal(9)), false)
  assert.equal(canSelectRecipient([supplierA], supplierA), true, 'already-selected people can always be deselected')
})
