// System Administrator integration through the existing login, session and routing. The HTTP layer is a synthetic
// stand-in that mirrors the server contract: /api/v1/admin answers only an active, organization-less
// SYSTEM_ADMINISTRATOR session and returns 403 to everyone else. Mutations mirror the server's CSRF, If-Match, eligibility
// and platform-account rules against per-test copies of the data. All people and organizations are fictional.
import { test, expect } from '@playwright/test'

const id = n => `7d1c0000-0000-4000-8000-${String(n).padStart(12, '0')}`
const shots = process.env.BUILDPRO_SCREENSHOT_DIR
const adminUser = { id: id(1), fullName: 'Synthetic Platform Admin', organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'] }

test('the platform administration workspace uses the shared theme', async ({ page }) => {
  await adminFixture(page)
  await page.goto('/admin')
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await page.getByRole('combobox', { name: 'Theme' }).selectOption('dark')
  await expect(page.locator('body')).toHaveCSS('background-color', 'rgb(17, 27, 24)')
  await expect(page).toHaveURL(/\/admin$/)
})
const baseOrganizations = [
  { organizationId: id(201), name: 'Synthetic Builder Co', type: 'CONSTRUCTION_COMPANY', status: 'ACTIVE', createdAt: '2026-03-01T00:00:00Z' },
  { organizationId: id(202), name: 'Synthetic Supply Co', type: 'SUPPLIER', status: 'INACTIVE', createdAt: '2026-04-01T00:00:00Z' },
]
const basePeople = [
  { userId: id(1), fullName: 'Synthetic Platform Admin', email: 'admin@example.test', organizationId: null, roles: ['SYSTEM_ADMINISTRATOR'], status: 'ACTIVE' },
  ...Array.from({ length: 30 }, (_, index) => ({ userId: id(100 + index), fullName: `Synthetic Member ${String(index + 1).padStart(2, '0')}`, email: `member${index + 1}@example.test`,
    organizationId: index % 3 === 2 ? id(202) : id(201), roles: index % 3 === 2 ? ['SUPPLIER'] : index % 3 ? ['SITE_ENGINEER'] : ['MANAGER'], status: index === 4 ? 'SUSPENDED' : 'ACTIVE' })),
]

async function adminFixture(page, { user = adminUser, signedIn = true } = {}) {
  const organizations = structuredClone(baseOrganizations); const people = structuredClone(basePeople)
  const versions = new Map(); const etag = key => `"${key.startsWith('o') ? 'ao' : 'au'}-v1.${String(versions.get(key) ?? 0).padStart(43, 'A')}"`
  const bump = key => versions.set(key, (versions.get(key) ?? 0) + 1)
  const state = { signedIn, user, calls: [], denyAdmin: false, people, organizations, mutations: [] }
  state.touch = key => bump(key) // Simulates a concurrent change made elsewhere.
  const session = () => ({ user: state.user, session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } })
  const reference = orgId => { const row = organizations.find(entry => entry.organizationId === orgId); return row && { organizationId: row.organizationId, name: row.name, type: row.type, status: row.status } }
  const dto = person => ({ userId: person.userId, fullName: person.fullName, email: person.email, organization: person.organizationId ? reference(person.organizationId) : null, roles: person.roles, status: person.status, createdAt: '2026-05-01T00:00:00Z' })
  const summary = row => { const members = people.filter(person => person.organizationId === row.organizationId)
    return { ...row, memberCount: members.length, activeMemberCount: members.filter(person => person.status === 'ACTIVE').length } }
  const roleCounts = rows => Object.fromEntries(['SYSTEM_ADMINISTRATOR', 'MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER'].map(role => [role, rows.filter(person => person.roles.includes(role)).length]))
  const paged = (rows, url) => { const number = Number(url.searchParams.get('page') ?? 1); const size = Number(url.searchParams.get('pageSize') ?? 25)
    return { data: rows.slice((number - 1) * size, number * size), page: { number, size, totalItems: rows.length, totalPages: Math.ceil(rows.length / size) } } }
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request(); const url = new URL(request.url()); const method = request.method()
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch(`http://127.0.0.1:5181${url.pathname}${url.search}`)
      return route.fulfill({ status: response.status, headers: { 'Content-Type': response.headers.get('Content-Type') || 'text/plain' }, body: Buffer.from(await response.arrayBuffer()) })
    }
    state.calls.push({ path: url.pathname, query: url.searchParams.toString(), method })
    const json = (value, status = 200, headers = {}) => route.fulfill({ status, contentType: 'application/json', headers: { 'Cache-Control': 'no-store', ...headers }, body: JSON.stringify(value) })
    const error = (status, code) => json({ status, code, requestId: 'synthetic-browser-request' }, status)
    if (url.pathname.endsWith('/auth/csrf')) return json({ requestToken: 'synthetic-csrf' })
    if (url.pathname.endsWith('/auth/login')) { state.signedIn = true; return json(session()) }
    if (url.pathname.endsWith('/auth/logout')) { state.signedIn = false; return route.fulfill({ status: 204 }) }
    if (url.pathname.endsWith('/me')) return state.signedIn ? json(session()) : error(401, 'AUTH_REQUIRED')
    if (!state.signedIn) return error(401, 'AUTH_REQUIRED')
    if (url.pathname === '/api/v1/notifications/unread-count') return json({ count: 0 })
    if (!url.pathname.startsWith('/api/v1/admin/')) return error(403, 'ACCESS_DENIED')
    const platformAdmin = state.user.organizationId === null && state.user.roles.includes('SYSTEM_ADMINISTRATOR') && !state.denyAdmin
    if (!platformAdmin) return error(403, 'ACCESS_DENIED')
    const parts = url.pathname.split('/').slice(4)
    if (method !== 'GET') {
      if (request.headers()['x-csrf-token'] !== 'synthetic-csrf') return error(400, 'AUTH_CSRF_INVALID')
      const body = request.postDataJSON(); const ifMatch = request.headers()['if-match']
      state.mutations.push({ method, path: url.pathname, body, ifMatch })
      if (method === 'POST' && parts.length === 1 && parts[0] === 'users') {
        if (Object.keys(body).sort().join() !== 'email,fullName,organizationId,password,roles') return error(400, 'ADMIN_INVALID_REQUEST')
        if ([...body.password].length < 15) return json({ status: 422, code: 'ADMIN_PASSWORD_REJECTED', reason: 'TOO_SHORT', errors: { password: ['invalid'] } }, 422)
        if (people.some(person => person.email === body.email.toLowerCase())) return json({ status: 409, code: 'ADMIN_DUPLICATE_EMAIL', errors: { email: ['invalid'] } }, 409)
        const org = organizations.find(row => row.organizationId === body.organizationId)
        if (!org || org.status !== 'ACTIVE') return error(409, 'ADMIN_ORGANIZATION_INACTIVE')
        const person = { userId: id(500 + people.length), fullName: body.fullName, email: body.email.toLowerCase(), organizationId: org.organizationId, roles: body.roles, status: 'ACTIVE' }
        people.push(person); return json(dto(person), 201, { ETag: etag('u' + person.userId) })
      }
      if (method === 'POST' && parts.length === 1 && parts[0] === 'organizations') {
        if (organizations.some(row => row.name.toLowerCase() === body.name.trim().toLowerCase())) return error(409, 'ADMIN_DUPLICATE_ORGANIZATION_NAME')
        const row = { organizationId: id(300 + organizations.length), name: body.name.trim(), type: body.type, status: 'ACTIVE', createdAt: '2026-12-11T00:00:00Z' }
        organizations.push(row); return json(summary(row), 201, { ETag: etag('o' + row.organizationId) })
      }
      if (method === 'PUT' && parts[0] === 'users' && ['roles', 'status'].includes(parts[2])) {
        const person = people.find(entry => entry.userId === parts[1]); if (!person) return error(404, 'ADMIN_USER_NOT_FOUND')
        if (!ifMatch) return error(428, 'ADMIN_PRECONDITION_REQUIRED')
        if (!person.organizationId) return error(409, 'ADMIN_PLATFORM_ACCOUNT_PROTECTED')
        if (ifMatch !== etag('u' + person.userId)) return error(412, 'ADMIN_VERSION_CONFLICT')
        if (parts[2] === 'roles') {
          const supplier = organizations.find(row => row.organizationId === person.organizationId).type === 'SUPPLIER'
          if (body.roles.some(role => supplier ? role !== 'SUPPLIER' : role === 'SUPPLIER')) return error(422, 'ADMIN_ROLE_NOT_ELIGIBLE')
          person.roles = body.roles
        } else person.status = body.status
        bump('u' + person.userId); return json(dto(person), 200, { ETag: etag('u' + person.userId) })
      }
      if (method === 'PUT' && parts[0] === 'organizations' && parts[2] === 'status') {
        const row = organizations.find(entry => entry.organizationId === parts[1]); if (!row) return error(404, 'ADMIN_ORGANIZATION_NOT_FOUND')
        if (ifMatch !== etag('o' + row.organizationId)) return error(412, 'ADMIN_VERSION_CONFLICT')
        row.status = body.status; bump('o' + row.organizationId); return json(summary(row), 200, { ETag: etag('o' + row.organizationId) })
      }
      return error(405, 'METHOD_NOT_ALLOWED')
    }
    if (parts[0] === 'system') return json({ apiStatus: 'AVAILABLE', applicationVersion: '1.0.0', environment: 'Testing', databaseStatus: 'AVAILABLE', databaseMajorVersion: 18,
      schemaVersion: '20261128201659_AddTaskManagement', pendingMigrations: 0, auditTrail: 'SERVER_LOG_ONLY', checkedAt: '2026-12-11T00:00:00Z' })
    if (parts[0] === 'dashboard') return json({ totalAccounts: people.length, accountStatuses: { ACTIVE: people.length - 1, INACTIVE: 0, SUSPENDED: 1 }, totalOrganizations: 2,
      organizationStatuses: { ACTIVE: 1, INACTIVE: 1 }, organizationTypes: { CONSTRUCTION_COMPANY: 1, SUPPLIER: 1 }, roleAssignments: roleCounts(people), activeAdministrators: 1 })
    if (parts[0] === 'users' && parts[1]) { const person = people.find(entry => entry.userId === parts[1]); return person ? json(dto(person), 200, { ETag: etag('u' + person.userId) }) : error(404, 'ADMIN_USER_NOT_FOUND') }
    if (parts[0] === 'users') {
      const search = (url.searchParams.get('search') ?? '').toLowerCase(); const org = url.searchParams.get('organizationId'); const role = url.searchParams.get('role'); const status = url.searchParams.get('status')
      const rows = people.filter(person => (!search || person.fullName.toLowerCase().includes(search) || person.email.includes(search)) && (!role || person.roles.includes(role)) && (!status || person.status === status)
        && (!org || (org === 'PLATFORM' ? person.organizationId === null : person.organizationId === org))).sort((a, b) => a.fullName.localeCompare(b.fullName))
      return json(paged(rows.map(dto), url))
    }
    if (parts[0] === 'organizations' && parts[1]) {
      const row = organizations.find(entry => entry.organizationId === parts[1]); if (!row) return error(404, 'ADMIN_ORGANIZATION_NOT_FOUND')
      const members = people.filter(person => person.organizationId === row.organizationId)
      return json({ organization: summary(row), members: members.map(({ userId, fullName, email, roles, status }) => ({ userId, fullName, email, roles, status })), roleAssignments: roleCounts(members) },
        200, { ETag: etag('o' + row.organizationId) })
    }
    if (parts[0] === 'organizations') return json(paged(organizations.filter(row => !url.searchParams.get('type') || row.type === url.searchParams.get('type')).map(summary), url))
    return error(404, 'NOT_FOUND')
  })
  return state
}

const adminCalls = state => state.calls.filter(call => call.path.startsWith('/api/v1/admin/'))
const businessCalls = state => state.calls.filter(call => !/^\/api\/v1\/(admin\/|auth\/|me$|notifications\/unread-count$)/.test(call.path))
const capture = async (page, name) => { if (shots) await page.screenshot({ path: `${shots}/${name}.png`, fullPage: true }) }

test('an administrator signs in through the existing login page and lands on the Admin Dashboard', async ({ page }) => {
  const state = await adminFixture(page, { signedIn: false })
  await page.goto('/')
  await page.getByLabel('Email address').fill('admin@example.test')
  await page.getByLabel('Password', { exact: true }).fill('fixture-only')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page).toHaveURL(/\/admin$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Welcome, Synthetic Platform Admin' })).toBeVisible()
  const metrics = page.getByRole('definition').filter({ hasText: 'accounts' }).first()
  await expect(metrics).toContainText('31')
  await expect(page.getByText('Data: live', { exact: true })).toBeVisible()
  const nav = page.getByRole('navigation', { name: 'Primary navigation' })
  for (const name of ['Admin Dashboard', 'Users', 'Organizations', 'Roles & Permissions', 'Monitoring', 'Settings', 'Notifications']) await expect(nav.getByRole('link', { name, exact: true })).toBeVisible()
  await expect(nav.getByRole('link', { name: /Projects|Dashboard$|Material Catalog|Purchase Orders|Messages/ }).filter({ hasNotText: 'Admin' })).toHaveCount(0)
  expect(businessCalls(state)).toEqual([])
  await capture(page, 'AD-01-dashboard-en')
})

test('direct Admin URLs, refresh and browser history work, and unknown records show not-found states', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto(`/admin/users/${id(104)}`)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Member 05' })).toBeVisible()
  await expect(page.getByText('Suspended').first()).toBeVisible()
  await page.reload()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Member 05' })).toBeVisible()
  await capture(page, 'AD-03-user-details-en')
  await page.getByRole('link', { name: 'Synthetic Builder Co' }).click()
  await expect(page).toHaveURL(`/admin/organizations/${id(201)}`)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Builder Co' })).toBeVisible()
  await page.goBack()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Member 05' })).toBeVisible()
  await page.goForward()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Builder Co' })).toBeVisible()
  await page.goto(`/admin/users/${id(999)}`)
  await expect(page.getByRole('heading', { name: 'Account not found' })).toBeAttached()
  await page.goto(`/admin/organizations/${id(999)}`)
  await expect(page.getByRole('heading', { name: 'Organization not found' })).toBeAttached()
  await page.goto('/admin/unknown')
  await expect(page.getByRole('heading', { level: 1, name: 'Page unavailable' })).toBeVisible()
  await page.goto('/projects')
  await expect(page.getByRole('heading', { level: 1, name: 'Page unavailable' })).toBeVisible()
  expect(businessCalls(state)).toEqual([])
})

test('the user directory uses server-side search, filters and pagination', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto('/admin/users')
  await expect(page.getByRole('heading', { level: 1, name: 'User Management' })).toBeVisible()
  await expect(page.getByText('Showing 1–25 of 31')).toBeVisible()
  await page.getByRole('navigation', { name: 'User pagination' }).getByRole('button', { name: 'Next' }).click()
  await expect(page.getByText('Showing 26–31 of 31')).toBeVisible()
  await page.getByLabel('Role', { exact: true }).selectOption('SUPPLIER')
  await expect(page.getByText('Showing 1–10 of 10')).toBeVisible()
  await page.getByLabel('Organization', { exact: true }).selectOption('PLATFORM')
  await expect(page.getByText('No accounts match these filters.')).toBeVisible()
  await page.getByLabel('Organization', { exact: true }).selectOption('ALL'); await page.getByLabel('Role', { exact: true }).selectOption('ALL')
  await page.getByLabel('Search full name or email').fill('member 07')
  await expect(page.getByText('Showing 1–1 of 1')).toBeVisible()
  await page.getByRole('button', { name: 'Inspect Synthetic Member 07' }).click()
  await expect(page.getByRole('complementary', { name: 'Identity inspector' })).toContainText('member7@example.test')
  await capture(page, 'AD-02-user-management-en')
  const queries = adminCalls(state).filter(call => call.path === '/api/v1/admin/users').map(call => call.query)
  expect(queries).toEqual(expect.arrayContaining(['page=1&pageSize=25', 'page=2&pageSize=25', 'page=1&pageSize=25&role=SUPPLIER', 'page=1&pageSize=25&organizationId=PLATFORM&role=SUPPLIER', 'page=1&pageSize=25&search=member+07']))
  await page.getByRole('button', { name: 'Provision User' }).click()
  await expect(page.getByRole('dialog', { name: 'Provision business account' })).toBeVisible()
  await page.keyboard.press('Escape')
  expect(state.calls.filter(call => call.method !== 'GET' && !call.path.startsWith('/api/v1/auth/'))).toEqual([])
})

test('organization screens, governance, monitoring and settings show live status and stay honest about missing APIs', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto('/admin/organizations')
  await expect(page.getByRole('heading', { level: 2, name: 'Synthetic Supply Co' })).toBeVisible()
  await page.getByRole('group', { name: 'Filter by organization type' }).getByRole('button', { name: /Suppliers/ }).click()
  await expect(page.getByRole('heading', { level: 2, name: 'Synthetic Builder Co' })).toHaveCount(0)
  expect(adminCalls(state).some(call => call.path === '/api/v1/admin/organizations' && call.query.includes('type=SUPPLIER'))).toBe(true)
  await capture(page, 'AD-04-organizations-en')
  await page.getByRole('link', { name: 'Synthetic Supply Co' }).click()
  await expect(page.getByRole('list', { name: 'Organization members' }).locator(':scope > li')).toHaveCount(10)
  await page.getByRole('button', { name: 'Activate organization' }).click()
  await expect(page.getByRole('dialog').getByRole('button', { name: 'Change status' })).toBeEnabled()
  await page.keyboard.press('Escape')
  await capture(page, 'AD-05-organization-workspace-en')
  await page.goto('/admin/roles')
  await page.getByRole('group', { name: 'Choose a role' }).getByRole('button', { name: /Supplier/ }).click()
  await expect(page.locator('.ad-role-panel .aw-figure-sm')).toContainText('10')
  await capture(page, 'AD-06-roles-en')
  await page.goto('/admin/monitoring')
  await expect(page.getByRole('heading', { name: 'Telemetry not configured' })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Live system status' })).toContainText('PostgreSQL 18')
  await expect(page.locator('.ad-metrics')).toContainText('Not configured')
  await capture(page, 'AD-07-monitoring-en')
  await page.goto('/admin/settings')
  await expect(page.getByText('Read-only Admin directory API')).toBeVisible()
  await capture(page, 'AD-08-settings-en')
  expect(state.calls.filter(call => call.method !== 'GET' && !call.path.startsWith('/api/v1/auth/'))).toEqual([])
})

test('a server denial is shown as an access state, and sign-out ends the Admin session', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto('/admin/users')
  await expect(page.getByText('Showing 1–25 of 31')).toBeVisible()
  state.denyAdmin = true
  await page.reload()
  await expect(page.getByText('This administrative view is unavailable to your account.')).toBeVisible()
  await expect(page.getByText('Synthetic Member 01')).toHaveCount(0)
  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  state.denyAdmin = false
  await page.goto('/admin/organizations')
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await page.getByLabel('Email address').fill('admin@example.test')
  await page.getByLabel('Password', { exact: true }).fill('fixture-only')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page).toHaveURL('/admin/organizations')
  await expect(page.getByRole('heading', { level: 1, name: 'Organization Management' })).toBeVisible()
})

test('Arabic switches the Admin workspace to RTL with translated screens', async ({ page }) => {
  await adminFixture(page)
  await page.goto('/admin')
  await page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name: 'العربية' }).click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await expect(page.getByRole('navigation', { name: 'التنقل الرئيسي' }).getByRole('link', { name: 'لوحة الإدارة' })).toBeVisible()
  await expect(page.getByText('البيانات: مباشرة', { exact: true })).toBeVisible()
  await capture(page, 'AD-01-dashboard-ar')
  await page.goto('/admin/users')
  await expect(page.getByRole('heading', { level: 1, name: 'إدارة المستخدمين' })).toBeVisible()
  await capture(page, 'AD-02-user-management-ar')
})

test('Admin screens fit a narrow mobile viewport without horizontal overflow', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 812 })
  await adminFixture(page)
  for (const path of ['/admin', '/admin/users', `/admin/users/${id(100)}`, '/admin/organizations', `/admin/organizations/${id(201)}`, '/admin/roles', '/admin/monitoring', '/admin/settings']) {
    await page.goto(path)
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await page.waitForLoadState('networkidle')
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
    expect(overflow, path).toBeLessThanOrEqual(1)
  }
  await capture(page, 'AD-08-settings-mobile')
})

test('administrators change business-account roles and status with confirmation, conflicts and refresh', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto(`/admin/users/${id(100)}`)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Member 01' })).toBeVisible()
  await page.getByRole('button', { name: 'Manage roles' }).click()
  const drawer = page.getByRole('dialog', { name: 'Manage role assignments' })
  await expect(drawer.getByRole('checkbox', { name: /Supplier/ })).toBeDisabled()
  await expect(drawer.getByRole('checkbox', { name: /System Administrator/ })).toBeDisabled()
  await expect(drawer.getByRole('button', { name: 'Update roles' })).toBeDisabled()
  await drawer.getByRole('checkbox', { name: 'Site Engineer' }).check()
  await drawer.getByRole('button', { name: 'Update roles' }).click()
  await expect(page.getByText('Roles updated. The account was signed out of its active sessions.')).toBeVisible()
  await expect(page.locator('.ad-role-card', { hasText: 'Site Engineer' })).toHaveClass(/is-assigned/)
  expect(state.mutations[0]).toEqual({ method: 'PUT', path: `/api/v1/admin/users/${id(100)}/roles`, body: { roles: ['MANAGER', 'SITE_ENGINEER'] }, ifMatch: `"au-v1.${'0'.padStart(43, 'A')}"` })
  await capture(page, 'AD-03-roles-updated-en')

  state.touch('u' + id(100))
  await page.getByRole('button', { name: 'Deactivate account' }).click()
  const dialog = page.getByRole('dialog', { name: 'Confirm account status change' })
  await dialog.getByRole('button', { name: 'Change status' }).click()
  await expect(dialog.getByRole('alert')).toContainText('This record was changed elsewhere.')
  await dialog.getByRole('button', { name: 'Reload latest' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Member 01' })).toBeVisible()
  await page.getByRole('button', { name: 'Deactivate account' }).click()
  await page.getByRole('dialog', { name: 'Confirm account status change' }).getByRole('button', { name: 'Change status' }).click()
  await expect(page.getByText('Account status changed. The account was signed out of its active sessions.')).toBeVisible()
  await expect(page.locator('.ad-profile')).toContainText('Inactive')
  expect(state.people.find(person => person.userId === id(100)).status).toBe('INACTIVE')

  await page.goto(`/admin/users/${id(1)}`)
  await expect(page.getByText('Platform administrator accounts are managed only with the operator bootstrap tool.')).toBeVisible()
  for (const name of ['Deactivate account', 'Suspend account']) await expect(page.getByRole('button', { name })).toBeDisabled()
  expect(state.mutations.every(mutation => !mutation.path.includes(id(1)))).toBe(true)
})

test('administrators register organizations and change organization status', async ({ page }) => {
  const state = await adminFixture(page)
  await page.goto('/admin/organizations')
  await page.getByRole('button', { name: 'Create Organization' }).click()
  const drawer = page.getByRole('dialog', { name: 'Create Organization' })
  await expect(drawer.getByRole('button', { name: 'Create Organization' })).toBeDisabled()
  await drawer.getByLabel('Organization name').fill('synthetic supply co')
  await drawer.getByLabel('Organization type').selectOption('SUPPLIER')
  await drawer.getByRole('button', { name: 'Create Organization' }).click()
  await expect(drawer.getByRole('alert')).toContainText('An organization with this name already exists.')
  await drawer.getByLabel('Organization name').fill('Synthetic North Steel')
  await drawer.getByRole('button', { name: 'Create Organization' }).click()
  await expect(page.getByText('Organization Synthetic North Steel was created.')).toBeVisible()
  await expect(page.getByRole('heading', { level: 2, name: 'Synthetic North Steel' })).toBeVisible()
  expect(state.mutations.at(-1)).toMatchObject({ method: 'POST', body: { name: 'Synthetic North Steel', type: 'SUPPLIER' } })

  await page.goto(`/admin/organizations/${id(201)}`)
  await page.getByRole('button', { name: 'Deactivate organization' }).click()
  const dialog = page.getByRole('dialog', { name: 'Change organization status?' })
  await expect(dialog).toContainText('Accounts, roles, projects and records are kept.')
  await dialog.getByRole('button', { name: 'Change status' }).click()
  await expect(page.getByText('Organization deactivated. Its members were signed out; accounts and records are kept.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Activate organization' })).toBeVisible()
  expect(state.organizations.find(row => row.organizationId === id(201)).status).toBe('INACTIVE')
  await capture(page, 'AD-05-organization-deactivated-en')
})

test('Arabic mutation dialogs are translated and keep RTL', async ({ page }) => {
  await adminFixture(page)
  await page.goto('/admin')
  await page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name: 'العربية' }).click()
  await page.goto(`/admin/users/${id(100)}`)
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await page.getByRole('button', { name: 'إدارة الأدوار' }).click()
  const drawer = page.getByRole('dialog')
  await expect(drawer).toContainText('يؤدي الحفظ إلى استبدال أدوار الحساب')
  await capture(page, 'AD-03-roles-drawer-ar')
})

test('administrators create business accounts with an initial password that is never kept or shown', async ({ page }) => {
  const state = await adminFixture(page)
  const secret = 'Granite-Harbor-Lantern-4471'
  await page.goto('/admin/users')
  await page.getByRole('button', { name: 'Provision User' }).click()
  const drawer = page.getByRole('dialog', { name: 'Provision business account' })
  const organizationSelect = drawer.getByLabel('Organization association')
  await expect(organizationSelect.locator('option', { hasText: 'Synthetic Supply Co' })).toHaveCount(0) // Inactive organizations are not offered.
  await expect(drawer.getByLabel('Initial password', { exact: true })).toHaveValue('')
  await expect(drawer.getByLabel('Initial password', { exact: true })).toHaveAttribute('type', 'password')
  await drawer.getByLabel('Full name').fill('Synthetic Newcomer')
  await drawer.getByLabel('Email address').fill('member1@example.test')
  await organizationSelect.selectOption(id(201))
  await expect(drawer.getByRole('checkbox', { name: 'Supplier' })).toHaveCount(0)
  await expect(drawer.getByRole('checkbox', { name: 'System Administrator' })).toHaveCount(0)
  await drawer.getByRole('checkbox', { name: 'Site Engineer' }).check()
  await drawer.getByLabel('Initial password', { exact: true }).fill(secret)
  await drawer.getByLabel('Confirm initial password').fill(secret + 'x')
  await drawer.getByRole('button', { name: 'Provision user' }).click()
  await expect(drawer.getByText('The two passwords do not match.')).toBeVisible()
  expect(state.mutations).toEqual([])
  await drawer.getByLabel('Confirm initial password').fill(secret)
  await drawer.getByRole('button', { name: 'Provision user' }).click()
  await expect(drawer.getByRole('alert')).toContainText('An account with this email address already exists.')
  await expect(drawer.getByLabel('Initial password', { exact: true })).toHaveValue('') // Cleared after a failed attempt.
  await drawer.getByLabel('Email address').fill('newcomer@example.test')
  await drawer.getByLabel('Initial password', { exact: true }).fill(secret)
  await drawer.getByLabel('Confirm initial password').fill(secret)
  await drawer.getByRole('button', { name: 'Provision user' }).click()
  await expect(page.getByText('Account Synthetic Newcomer was created. Hand over the initial password in person or by phone.')).toBeVisible()
  await expect(page.getByRole('dialog')).toHaveCount(0)
  expect(state.mutations.at(-1)).toEqual({ method: 'POST', path: '/api/v1/admin/users', ifMatch: undefined,
    body: { fullName: 'Synthetic Newcomer', email: 'newcomer@example.test', organizationId: id(201), roles: ['SITE_ENGINEER'], password: secret } })
  expect(await page.content()).not.toContain(secret)
  const stored = await page.evaluate(() => JSON.stringify({ local: { ...localStorage }, session: { ...sessionStorage } }))
  expect(stored).not.toContain(secret)
  await page.getByRole('button', { name: 'Provision User' }).click()
  await expect(page.getByRole('dialog', { name: 'Provision business account' }).getByLabel('Initial password', { exact: true })).toHaveValue('')
  await capture(page, 'AD-02-provision-en')
})
