import assert from 'node:assert/strict'
import test from 'node:test'
import { createFixtureSource, unavailableSource } from './fixtureSource.js'

const organizationId = 'company'
const directory = {
  organizations: [{ organizationId, name: 'Example Company', type: 'CONSTRUCTION_COMPANY', status: 'ACTIVE' }],
  users: [
    { userId: 'a', fullName: 'Preview Admin', email: 'admin@example.test', organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'], status: 'ACTIVE' },
    { userId: 'b', fullName: 'Preview Manager', email: 'manager@example.test', organizationId, roles: ['MANAGER', 'PROCUREMENT_OFFICER'], status: 'ACTIVE' },
  ],
}

test('sample assignments can overlap and directory filters respect organization scope', async () => {
  const source = createFixtureSource(directory)
  const { roleAssignments } = await source.dashboard()
  assert.equal(roleAssignments.MANAGER, 1)
  assert.equal(roleAssignments.PROCUREMENT_OFFICER, 1)
  const query = { role: 'MANAGER', search: ' MANAGER@', organizationId, status: 'ACTIVE' }
  const result = await source.users(query)
  assert.deepEqual(result.data.map(row => row.userId), ['b'])
  assert.equal((await source.users({ ...query, organizationId: 'PLATFORM' })).page.totalItems, 0)
  assert.equal((await source.users({ page: 2, pageSize: 1 })).page.totalPages, 2)
})

test('the preview returns detached roles and rejects missing or unavailable resources', async () => {
  const source = createFixtureSource(directory)
  const first = await source.user('b')
  first.roles.length = 0
  assert.deepEqual((await source.user('b')).roles, ['MANAGER', 'PROCUREMENT_OFFICER'])
  await assert.rejects(source.user('unknown'), { status: 404 })
  await assert.rejects(source.organization('unknown'), { status: 404 })
  await assert.rejects(unavailableSource.settings(), { status: 503 })
})
