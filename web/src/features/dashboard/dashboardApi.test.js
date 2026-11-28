import assert from 'node:assert/strict'
import test from 'node:test'
import { dashboardRoles, dashboardViews, readDashboard } from './dashboardApi.js'

const recordId = '019a2f32-1234-7000-8000-000000000950'
const countsFor = role => Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 0]))

test('selects eligible roles in dashboard order and sends a cancellable read through auth', async () => {
  assert.deepEqual(dashboardRoles({ organizationId: 'org', roles: ['SITE_ENGINEER', 'MANAGER', 'SYSTEM_ADMINISTRATOR'] }),
    ['MANAGER', 'SITE_ENGINEER'])
  assert.deepEqual(dashboardRoles({ organizationId: null, roles: ['MANAGER'] }), [])
  const { signal } = new AbortController()
  const roles = {
    MANAGER: '/material-requests/',
    PROCUREMENT_OFFICER: '/rfqs/',
    SITE_ENGINEER: '/deliveries/',
    SUPPLIER: '/supplier/rfqs/',
  }
  for (const [role, path] of Object.entries(roles)) {
    const result = await readDashboard(async (route, options) => {
      assert.equal(route, '/dashboard?role=' + role)
      assert.equal(options.signal, signal)
      return { data: { role, counts: countsFor(role), preview: [{ id: recordId, title: 'Record' }] } }
    }, role, signal)
    assert.ok(result.metrics.every(metric => metric.count === 0))
    assert.deepEqual(result.preview, [{ href: path + recordId, title: 'Record' }])
  }
})

test('rejects wrong scopes, absent counts and invalid destinations without exposing server details', async () => {
  const role = 'MANAGER'
  const counts = countsFor(role)
  const result = { role, counts, preview: [] }
  for (const data of [
    { ...result, role: 'SUPPLIER' },
    { ...result, counts: { ...counts, activeProjects: -1 } },
    { ...result, counts: {} },
    { ...result, preview: [{ id: '../account', title: 'Record' }] },
  ]) {
    await assert.rejects(readDashboard(async () => ({ data }), role), { status: 503 })
  }
  await assert.rejects(readDashboard(async () => { throw Object.assign(new Error('private'), { status: 403 }) }, role), {
    message: 'This dashboard is unavailable to your account.',
    status: 403,
  })
})
