import assert from 'node:assert/strict'
import test from 'node:test'
import { eligibleRoles, filterLogs, filterUsers, findById, lifecycleSafeguards, paginate, percent, redact, roleAssignments } from './adminModel.js'
import { matrixRoles, policyRows, roleProfiles } from './policyMatrix.js'

const users = [
  { userId: 'a', fullName: 'Ada Admin', email: 'ada@example.test', organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'], status: 'ACTIVE' },
  { userId: 'b', fullName: 'Ben Builder', email: 'ben@build.test', organizationId: 'o1', roles: ['MANAGER', 'PROCUREMENT_OFFICER'], status: 'ACTIVE' },
  { userId: 'c', fullName: 'Cara Civil', email: 'cara@build.test', organizationId: 'o1', roles: ['SITE_ENGINEER'], status: 'SUSPENDED' },
  { userId: 'd', fullName: 'Dan Depot', email: 'dan@supply.test', organizationId: 'o2', roles: ['SUPPLIER'], status: 'INACTIVE' },
]

test('percentages are null for zero denominators and incomplete data instead of invented values', () => {
  assert.equal(percent(0, 0), null)
  assert.equal(percent(3, 4), 75)
  assert.equal(percent(undefined, 4), null)
  assert.equal(percent(1, -1), null)
})

test('role assignments overlap and eligibility follows the account type', () => {
  assert.deepEqual(roleAssignments(users), { SYSTEM_ADMINISTRATOR: 1, MANAGER: 1, SITE_ENGINEER: 1, PROCUREMENT_OFFICER: 1, SUPPLIER: 1 })
  assert.deepEqual(eligibleRoles(null), ['SYSTEM_ADMINISTRATOR'])
  assert.deepEqual(eligibleRoles({ type: 'SUPPLIER' }), ['SUPPLIER'])
  assert.deepEqual(eligibleRoles({ type: 'CONSTRUCTION_COMPANY' }), ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'])
})

test('user filters combine status, name or email search, organization (including platform) and role', () => {
  assert.deepEqual(filterUsers(users, { status: 'ACTIVE' }).map(user => user.userId), ['a', 'b'])
  assert.deepEqual(filterUsers(users, { search: 'BUILD.TEST' }).map(user => user.userId), ['b', 'c'])
  assert.deepEqual(filterUsers(users, { organizationId: 'PLATFORM' }).map(user => user.userId), ['a'])
  assert.deepEqual(filterUsers(users, { role: 'PROCUREMENT_OFFICER' }).map(user => user.userId), ['b'])
  assert.deepEqual(filterUsers(users, { organizationId: 'o1', status: 'SUSPENDED' }).map(user => user.userId), ['c'])
})

test('pagination clamps pages and reports ranges, including the empty case', () => {
  assert.deepEqual(paginate([1, 2, 3, 4, 5], 2, 2), { rows: [3, 4], number: 2, totalPages: 3, from: 3, to: 4, total: 5 })
  assert.equal(paginate([1, 2, 3], 9, 2).number, 2)
  assert.deepEqual(paginate([], 1, 8), { rows: [], number: 1, totalPages: 1, from: 0, to: 0, total: 0 })
})

test('unknown identifiers return null rather than falling back to another record', () => {
  assert.equal(findById(users, 'userId', 'zzz'), null)
  assert.equal(findById(users, 'userId', 'c').fullName, 'Cara Civil')
})

test('proposed lifecycle safeguards flag self-changes and the last active administrator', () => {
  assert.deepEqual(lifecycleSafeguards(users[0], 1, 'a'), { self: true, lastActiveAdmin: true })
  assert.deepEqual(lifecycleSafeguards(users[0], 2, 'b'), { self: false, lastActiveAdmin: false })
  assert.deepEqual(lifecycleSafeguards(users[1], 1, 'a'), { self: false, lastActiveAdmin: false })
  assert.equal(lifecycleSafeguards(users[0], undefined, 'b').lastActiveAdmin, false)
})

test('log filtering and defensive redaction never surface secrets', () => {
  const events = [{ severity: 'INFO' }, { severity: 'ERROR' }]
  assert.equal(filterLogs(events, 'ERROR').length, 1)
  assert.equal(filterLogs(events, 'ALL').length, 2)
  assert.equal(redact('login failed token=abc123'), 'login failed token=[redacted]')
  assert.doesNotMatch(redact('Authorization: Bearer eyJhbGciOi.x.y'), /eyJhbGciOi/)
  assert.doesNotMatch(redact('Host=db;Password=s3cret;'), /s3cret/)
  assert.doesNotMatch(redact('Bearer abc.def.ghi'), /abc\.def/)
})

test('the policy matrix covers every role, limits verified Admin writes to the implemented Admin API and grants Admins no business access', () => {
  for (const row of policyRows) assert.deepEqual(Object.keys(row.cells).sort(), [...matrixRoles].sort())
  for (const row of policyRows.filter(entry => entry.evidence === 'proposed')) assert.equal(row.cells.SYSTEM_ADMINISTRATOR, 'proposed')
  const verified = policyRows.filter(entry => entry.evidence === 'verified')
  for (const row of verified.filter(entry => entry.group === 'Platform administration')) {
    const implementedWrites = ['Change business-account roles and status', 'Register organizations and change their status']
    assert.equal(row.cells.SYSTEM_ADMINISTRATOR, implementedWrites.includes(row.operation) ? 'allowed' : 'read', row.operation)
    for (const role of matrixRoles.filter(role => role !== 'SYSTEM_ADMINISTRATOR')) assert.equal(row.cells[role], 'none')
  }
  for (const row of verified.filter(entry => entry.group !== 'Platform administration')) assert.equal(row.cells.SYSTEM_ADMINISTRATOR, 'none')
  assert.equal(roleProfiles.SYSTEM_ADMINISTRATOR.status, 'verified')
})
