import assert from 'node:assert/strict'
import test from 'node:test'
import { adminQuery, createAdminApi, isPlatformAdministrator, parseDashboard, parseUser } from './adminApi.js'
import { adminRoute, privatePath } from '../../app/navigation.js'

const userId = '7d1c0000-0000-4000-8000-000000000101'
const orgId = '7d1c0000-0000-4000-8000-000000000201'
const user = { userId, fullName: 'Synthetic Person', email: 'person@example.test', organization: { organizationId: orgId, name: 'Synthetic Tenant', type: 'SUPPLIER', status: 'ACTIVE' },
  roles: ['SUPPLIER'], status: 'ACTIVE', createdAt: '2026-01-01T00:00:00Z' }

test('the Admin interface is selected only for organization-less System Administrator sessions', () => {
  assert.equal(isPlatformAdministrator({ organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'] }), true)
  assert.equal(isPlatformAdministrator({ organizationId: orgId, roles: ['SYSTEM_ADMINISTRATOR'] }), false)
  assert.equal(isPlatformAdministrator({ organizationId: null, roles: ['MANAGER'] }), false)
  assert.equal(isPlatformAdministrator({ organizationId: undefined, roles: ['SYSTEM_ADMINISTRATOR'] }), false)
  assert.equal(isPlatformAdministrator(null), false)
})

test('Admin routes accept only known sections and canonical identifiers, and survive sign-in as private paths', () => {
  assert.deepEqual(adminRoute('/admin'), { section: 'dashboard' })
  assert.deepEqual(adminRoute('/admin/users'), { section: 'users' })
  assert.deepEqual(adminRoute(`/admin/users/${userId.toUpperCase()}`), { section: 'users', id: userId })
  assert.deepEqual(adminRoute(`/admin/organizations/${orgId}`), { section: 'organizations', id: orgId })
  for (const path of ['/admin/', '/admin/secrets', `/admin/roles/${userId}`, '/admin/users/not-a-guid', `/admin/users/${userId}/edit`, '/administration'])
    assert.equal(adminRoute(path), null, path)
  assert.equal(privatePath('/admin/settings'), true)
  assert.equal(privatePath('/admin/unknown'), false)
})

test('directory queries omit "ALL" and blank filters and trim search text', () => {
  assert.equal(adminQuery({ page: 2, pageSize: 25, search: '  lina ', organizationId: 'PLATFORM', role: 'ALL', status: '' }), '?page=2&pageSize=25&search=lina&organizationId=PLATFORM')
  assert.equal(adminQuery({ type: 'ALL', status: 'ALL' }), '')
  assert.equal(adminQuery({ search: 'a&b=c' }), '?search=a%26b%3Dc')
})

test('responses are validated strictly and unknown codes are rejected', () => {
  assert.deepEqual(parseUser(user), user)
  assert.equal(parseUser({ ...user, organization: null }).organization, null)
  assert.throws(() => parseUser({ ...user, status: 'DELETED' }), { status: 503 })
  assert.throws(() => parseUser({ ...user, roles: ['OWNER'] }), { status: 503 })
  assert.throws(() => parseUser({ ...user, userId: 'x' }), { status: 503 })
  const dashboard = parseDashboard({ totalAccounts: 2, accountStatuses: { ACTIVE: 2 }, totalOrganizations: 0, organizationStatuses: {}, organizationTypes: {}, roleAssignments: { SYSTEM_ADMINISTRATOR: 1 }, activeAdministrators: 1 })
  assert.deepEqual(dashboard.accountStatuses, { ACTIVE: 2, INACTIVE: 0, SUSPENDED: 0 })
  assert.equal(dashboard.roleAssignments.MANAGER, 0)
  assert.throws(() => parseDashboard({ ...dashboard, totalAccounts: -1 }), { status: 503 })
})

test('the client reads only /admin paths and maps failures to sanitized messages', async () => {
  const calls = []
  const ok = data => async (path, options) => { calls.push([path, options.method]); return { data } }
  await createAdminApi(ok({ data: [user], page: { number: 1, size: 25, totalItems: 1, totalPages: 1 } })).users({ page: 1, pageSize: 25, role: 'SUPPLIER' })
  await createAdminApi(ok(user)).user(userId.toUpperCase())
  assert.deepEqual(calls, [['/admin/users?page=1&pageSize=25&role=SUPPLIER', undefined], [`/admin/users/${userId}`, undefined]])
  const failing = status => createAdminApi(async () => { throw Object.assign(new Error('raw server text'), { status }) })
  await assert.rejects(failing(403).dashboard(), { status: 403, message: 'This administrative view is unavailable to your account.' })
  await assert.rejects(failing(404).organization(orgId), { status: 404, message: 'No record matches this identifier.' })
  await assert.rejects(failing(500).dashboard(), { status: 500, message: 'The administration data could not be loaded. Try again.' })
  await assert.rejects(createAdminApi(async () => { throw new DOMException('stop', 'AbortError') }).dashboard(), { name: 'AbortError' })
})

test('mutations send only the expected body with the reviewed revision and never echo server text', async () => {
  const calls = []
  const api = createAdminApi(async (path, options) => { calls.push({ path, ...options }); return { data: user, etag: '"au-v1.next"' } })
  const updated = await api.setUserRoles(userId, '"au-v1.reviewed"', ['SUPPLIER'])
  assert.equal(updated.revision, '"au-v1.next"')
  assert.deepEqual(calls[0], { path: `/admin/users/${userId}/roles`, method: 'PUT', body: { roles: ['SUPPLIER'] }, ifMatch: '"au-v1.reviewed"', problemFields: ['roles', 'status', 'name', 'type', 'fullName', 'email', 'organizationId', 'password'] })
  await api.setUserStatus(userId, '"au-v1.reviewed"', 'INACTIVE')
  assert.deepEqual([calls[1].method, calls[1].body], ['PUT', { status: 'INACTIVE' }])
  assert.throws(() => api.setUserRoles(userId, '"r"', ['SYSTEM_ADMINISTRATOR']), { status: 503 })
  assert.throws(() => api.setUserStatus(userId, '"r"', 'DELETED'), { status: 503 })
  assert.equal(calls.length, 2) // Client-side guards stop unsupported values before any request.

  const organizationApi = createAdminApi(async (path, options) => { calls.push({ path, ...options })
    return { data: { organizationId: orgId, name: 'North Steel', type: 'SUPPLIER', status: 'ACTIVE', createdAt: '2026-01-01T00:00:00Z', memberCount: 0, activeMemberCount: 0 }, etag: '"ao-v1.x"' } })
  await organizationApi.createOrganization('North Steel', 'SUPPLIER')
  assert.deepEqual([calls[2].path, calls[2].method, calls[2].body, calls[2].ifMatch], ['/admin/organizations', 'POST', { name: 'North Steel', type: 'SUPPLIER' }, undefined])
  await organizationApi.setOrganizationStatus(orgId, '"ao-v1.x"', 'INACTIVE')
  assert.deepEqual([calls[3].path, calls[3].ifMatch], [`/admin/organizations/${orgId}/status`, '"ao-v1.x"'])

  const rejecting = (status, code) => createAdminApi(async () => { throw Object.assign(new Error('raw server text'), { status, code, fields: ['roles'] }) })
  await assert.rejects(rejecting(412, 'ADMIN_VERSION_CONFLICT').setUserStatus(userId, '"r"', 'ACTIVE'),
    { status: 412, code: 'ADMIN_VERSION_CONFLICT', message: 'This record was changed elsewhere. Reload it and review the change before trying again.' })
  await assert.rejects(rejecting(409, 'ADMIN_PLATFORM_ACCOUNT_PROTECTED').setUserStatus(userId, '"r"', 'ACTIVE'),
    { message: 'Platform administrator accounts are managed only with the operator bootstrap tool.' })
  await assert.rejects(rejecting(422, 'UNKNOWN').setUserRoles(userId, '"r"', ['MANAGER']), { status: 422, fields: ['roles'], message: 'Check the highlighted value and try again.' })
})

test('detail reads carry the revision and system status is validated', async () => {
  const api = createAdminApi(async path => path === '/admin/system'
    ? { data: { apiStatus: 'AVAILABLE', applicationVersion: '1.0.0', environment: 'Production', databaseStatus: 'AVAILABLE', databaseMajorVersion: 18,
      schemaVersion: '20261128201659_AddTaskManagement', pendingMigrations: 0, auditTrail: 'SERVER_LOG_ONLY', checkedAt: '2026-12-11T00:00:00Z' } }
    : { data: user, etag: '"au-v1.current"' })
  assert.equal((await api.user(userId)).revision, '"au-v1.current"')
  assert.equal((await api.system()).databaseMajorVersion, 18)
  const bad = createAdminApi(async () => ({ data: { apiStatus: 'AVAILABLE', connectionString: 'x' } }))
  await assert.rejects(bad.system(), { status: 503 })
})

test('account creation sends only the explicit fields and maps credential failures without echoing them', async () => {
  const calls = []
  const api = createAdminApi(async (path, options) => { calls.push({ path, ...options }); return { data: user, etag: '"au-v1.new"' } })
  const created = await api.createUser({ fullName: 'Synthetic Person', email: 'person@example.test', organizationId: orgId.toUpperCase(), roles: ['SUPPLIER'], password: 'Granite-Harbor-Lantern-4471' })
  assert.equal(created.userId, userId)
  assert.equal(Object.hasOwn(created, 'password'), false)
  assert.deepEqual([calls[0].path, calls[0].method, calls[0].ifMatch], ['/admin/users', 'POST', undefined])
  assert.deepEqual(calls[0].body, { fullName: 'Synthetic Person', email: 'person@example.test', organizationId: orgId, roles: ['SUPPLIER'], password: 'Granite-Harbor-Lantern-4471' })
  assert.throws(() => api.createUser({ fullName: 'A', email: 'a@example.test', organizationId: orgId, roles: ['SYSTEM_ADMINISTRATOR'], password: 'x' }), { status: 503 })
  assert.equal(calls.length, 1)
  const rejecting = code => createAdminApi(async () => { throw Object.assign(new Error('Granite-Harbor-Lantern-4471'), { status: code === 'ADMIN_DUPLICATE_EMAIL' ? 409 : 422, code, fields: ['password'] }) })
  await assert.rejects(rejecting('ADMIN_PASSWORD_REJECTED').createUser({ fullName: 'A', email: 'a@example.test', organizationId: orgId, roles: ['MANAGER'], password: 'Granite-Harbor-Lantern-4471' }),
    error => error.message === 'The initial password does not meet the credential policy.' && !error.message.includes('Granite') && error.fields.includes('password'))
  await assert.rejects(rejecting('ADMIN_DUPLICATE_EMAIL').createUser({ fullName: 'A', email: 'a@example.test', organizationId: orgId, roles: ['MANAGER'], password: 'Granite-Harbor-Lantern-4471' }),
    { message: 'An account with this email address already exists.' })
})
