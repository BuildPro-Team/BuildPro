import assert from 'node:assert/strict'
import test from 'node:test'
import { eligibleRoles, lifecycleSafeguards, percent } from './adminModel.js'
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

test('role eligibility follows the account type', () => {
  assert.deepEqual(eligibleRoles(null), ['SYSTEM_ADMINISTRATOR'])
  assert.deepEqual(eligibleRoles({ type: 'SUPPLIER' }), ['SUPPLIER'])
  assert.deepEqual(eligibleRoles({ type: 'CONSTRUCTION_COMPANY' }), ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'])
})

test('lifecycle safeguards flag self-changes and the last active administrator', () => {
  assert.deepEqual(lifecycleSafeguards(users[0], 1, 'a'), { self: true, lastActiveAdmin: true })
  assert.deepEqual(lifecycleSafeguards(users[0], 2, 'b'), { self: false, lastActiveAdmin: false })
  assert.deepEqual(lifecycleSafeguards(users[1], 1, 'a'), { self: false, lastActiveAdmin: false })
  assert.equal(lifecycleSafeguards(users[0], undefined, 'b').lastActiveAdmin, false)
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
