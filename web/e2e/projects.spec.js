import { test, expect } from '@playwright/test'
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

async function openProjects(page) {
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  const menu = page.getByRole('button', { name: 'Toggle navigation' })
  if (await menu.isVisible()) await menu.click()
  await page.getByRole('link', { name: 'Projects', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Projects', exact: true })).toBeVisible()
}
async function signIn(page) {
  await page.getByLabel('Email address').fill('synthetic@example.test'); await page.getByLabel('Password', { exact: true }).fill('synthetic-only')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
}
for (const width of [320, 390, 768, 1024, 1440]) test(`Manager Project workflow is responsive and keyboard accessible at ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 }); const state = await projectsFixture(page)
  await page.goto('/'); await openProjects(page)
  await page.getByRole('button', { name: 'New Project', exact: true }).click()
  await expect(page.getByLabel('Project name', { exact: true })).toBeFocused()
  await page.getByRole('button', { name: 'Create Project', exact: true }).click(); await expect(page.getByText('Enter a Project name of 1–200 characters.')).toBeVisible()
  await page.getByLabel('Project name', { exact: true }).fill('Synthetic Web Project ' + width)
  await page.getByRole('button', { name: 'Create Project', exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Web Project ' + width })).toBeVisible()
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByLabel('New Project name').fill('Renamed synthetic Project')
  await page.getByRole('button', { name: 'Save name' }).click(); await expect(page.getByRole('heading', { level: 1, name: 'Renamed synthetic Project' })).toBeVisible()
  await page.getByRole('button', { name: 'Add members', exact: true }).click()
  await page.getByRole('button', { name: 'Add Synthetic Person 01', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).toContainText('Synthetic Person 01')
  await page.getByRole('button', { name: 'Remove Synthetic Person 01', exact: true }).click()
  const removal = page.getByRole('dialog', { name: 'Remove Project member?' })
  await expect(removal.getByRole('button', { name: 'Cancel', exact: true })).toBeFocused()
  await page.keyboard.press('Escape'); await expect(removal).toHaveCount(0)
  await page.getByRole('button', { name: 'Remove Synthetic Person 01', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Remove member', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Person 01')
  await page.getByRole('button', { name: 'Complete Project', exact: true }).click()
  const complete = page.getByRole('dialog', { name: 'Complete Project?' })
  await expect(complete.getByRole('button', { name: 'Cancel' })).toBeFocused()
  await page.keyboard.press('Tab'); await expect(complete.getByRole('button', { name: 'Confirm completion' })).toBeFocused()
  await page.keyboard.press('Tab'); await expect(complete.getByRole('button', { name: 'Cancel' })).toBeFocused()
  await complete.getByRole('button', { name: 'Confirm completion' }).click()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Rename Project', exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Add Synthetic Person 01', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).toContainText('Synthetic Person 01')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.reload(); await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  expect(state.calls.filter(call => ['POST', 'PATCH', 'DELETE'].includes(call.method) && call.path.includes('/projects')).every(call => call.csrf === 'synthetic-bound-csrf')).toBe(true)
  expect(state.calls.some(call => call.authorization)).toBe(false)
  await page.getByRole('button', { name: 'Sign out', exact: true }).click(); await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await expect(page.getByText('Renamed synthetic Project', { exact: true })).toHaveCount(0)
})

for (const role of ['SITE_ENGINEER', 'PROCUREMENT_OFFICER']) test(`${role} only sees assigned read-only Projects`, async ({ page }) => {
  const state = await projectsFixture(page, { roles: [role] }); const projectId = fixtureId(1)
  await page.goto('/projects'); await expect(page.getByText('No Projects found')).toBeVisible()
  state.members.get(projectId).push({ projectId, userId: state.userId, fullName: 'Synthetic Reader', buyerRoles: [role], joinedAt: '2026-10-28T00:00:00Z', etag: fixtureTag('pm-v1', 500) })
  await page.getByRole('button', { name: 'Refresh Projects' }).click()
  await page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true }).click()
  await expect(page.getByText('You have read-only access to this Project.')).toBeVisible()
  for (const name of ['New Project', 'Rename Project', 'Complete Project', 'Add members']) await expect(page.getByRole('button', { name, exact: true })).toHaveCount(0)
  expect(state.calls.some(call => /\/members|eligible-members/.test(call.path))).toBe(false)
})

for (const role of ['SUPPLIER', 'SYSTEM_ADMINISTRATOR']) test(`${role}-only has no general Project navigation or API calls`, async ({ page }) => {
  const state = await projectsFixture(page, { roles: [role] }); await page.goto('/projects')
  await expect(page.getByRole('heading', { name: 'Project access unavailable' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Projects', exact: true })).toHaveCount(0)
  expect(state.calls.some(call => call.path.includes('/projects'))).toBe(false)
})

test('deep links survive restoration and browser history, while invalid IDs are safe', async ({ page }) => {
  await projectsFixture(page); await page.goto('/projects/' + fixtureId(1))
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
  await page.getByRole('link', { name: 'Back to Projects' }).click(); await expect(page).toHaveURL(/\/projects$/)
  await page.goBack(); await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
  await page.goForward(); await expect(page.getByRole('heading', { name: 'Projects', exact: true })).toBeVisible()
  await page.goto('/projects/invalid'); await expect(page.getByRole('heading', { name: 'Project unavailable', exact: true })).toBeVisible()
})

test('anonymous deep link is restored only after real gate sign-in', async ({ page }) => {
  await projectsFixture(page, { signedIn: false }); await page.goto('/projects/' + fixtureId(1))
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible(); await expect(page.getByText('Synthetic Harbor Project')).toHaveCount(0)
  await signIn(page); await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
})

test('search, status, sort and server pagination use bounded requests without render loops', async ({ page }) => {
  const state = await projectsFixture(page, { people: 30 })
  for (let index = 0; index < 27; index++) state.projects.push({ ...state.projects[0], projectId: fixtureId(200 + index), name: `Synthetic ${String(index).padStart(2, '0')}`, status: index % 2 ? 'ACTIVE' : 'COMPLETED' })
  await page.goto('/projects'); await expect(page.getByText('28 Projects available')).toBeVisible()
  await page.getByRole('navigation', { name: 'Projects pagination' }).getByRole('button', { name: 'Next' }).click()
  await expect(page.getByText('Page 2 of 2')).toBeVisible()
  await page.getByLabel('Search projects', { exact: true }).fill('Harbor'); await page.getByRole('form', { name: 'Projects filters' }).getByRole('button', { name: 'Search', exact: true }).click()
  await expect(page.getByText('1 Project available')).toBeVisible()
  const before = state.calls.filter(call => call.path === '/api/v1/projects').length
  await page.getByLabel('Search projects', { exact: true }).fill('not submitted')
  await expect(page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true })).toBeVisible()
  expect(state.calls.filter(call => call.path === '/api/v1/projects').length).toBe(before)
  await page.getByLabel('Status', { exact: true }).selectOption('COMPLETED'); await expect(page.getByText('No Projects found')).toBeVisible()
  await page.getByLabel('Name order', { exact: true }).selectOption('desc')
  await expect.poll(() => state.calls.some(call => call.query.includes('direction=desc'))).toBe(true)
})

test('eligible and roster search/pagination, self-removal and completed access administration', async ({ page }) => {
  const state = await projectsFixture(page, { people: 30 }); await page.goto('/projects/' + fixtureId(1))
  await page.getByRole('button', { name: 'Add members', exact: true }).click()
  const picker = page.getByRole('region', { name: 'Eligible people' })
  await picker.getByRole('navigation', { name: 'Eligible people pagination' }).getByRole('button', { name: 'Next' }).click()
  await expect(picker.getByText('Page 2 of 2')).toBeVisible()
  await picker.getByLabel('Search eligible people', { exact: true }).fill('Person 30'); await picker.getByRole('button', { name: 'Search', exact: true }).click()
  await picker.getByRole('button', { name: 'Add Synthetic Person 30' }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).toContainText('Synthetic Person 30')
  await page.getByLabel('Search members', { exact: true }).fill('Person 30'); await page.getByRole('form', { name: 'Members filters' }).getByRole('button', { name: 'Search', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Manager')
  await page.getByLabel('Search members', { exact: true }).fill(''); await page.getByRole('form', { name: 'Members filters' }).getByRole('button', { name: 'Search', exact: true }).click()
  await page.getByRole('button', { name: 'Remove Synthetic Manager', exact: true }).click(); await page.getByRole('dialog').getByRole('button', { name: 'Remove member' }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Manager')
  await expect(page.getByRole('button', { name: 'Complete Project', exact: true })).toBeVisible()
  expect(state.members.get(fixtureId(1)).some(member => member.userId === state.userId)).toBe(false)
})

test('successful Project rename returns keyboard focus to the Rename Project action', async ({ page }) => {
  await projectsFixture(page, { roles: ['MANAGER'] })
  await page.goto('/projects/' + fixtureId(1))

  const rename = page.getByRole('banner').getByRole('button', { name: 'Rename Project', exact: true })
  await rename.press('Enter')
  const name = page.getByLabel('New Project name', { exact: true })
  await expect(name).toBeFocused()
  await name.fill('Renamed Harbor Project')
  await page.getByRole('button', { name: 'Save name', exact: true }).press('Enter')

  await expect(page.getByRole('heading', { level: 1, name: 'Renamed Harbor Project', exact: true })).toBeVisible()
  await expect(name).toHaveCount(0)
  await expect(rename).toBeFocused()
})

test('stale rename reloads fresh revision, retains draft and requires another deliberate submit', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1))
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click(); await page.getByLabel('New Project name').fill('My retained draft')
  state.next = { method: 'PATCH', status: 412, code: 'PROJECT_VERSION_CONFLICT', change: state => { state.projects[0].name = 'Concurrent name'; state.projects[0].etag = fixtureTag('p-v1', 900) } }
  await page.getByRole('button', { name: 'Save name' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Concurrent name' })).toBeVisible(); await expect(page.getByLabel('New Project name')).toHaveValue('My retained draft')
  expect(state.calls.filter(call => call.method === 'PATCH').length).toBe(1)
  await page.getByRole('button', { name: 'Save name' }).click(); await expect(page.getByRole('heading', { level: 1, name: 'My retained draft' })).toBeVisible()
  expect(state.calls.filter(call => call.method === 'PATCH').at(-1).ifMatch).toBe(fixtureTag('p-v1', 900))
})

test('removed/re-added membership needs a new row token and fresh confirmation after 412', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1)); await page.getByRole('button', { name: 'Remove Synthetic Manager', exact: true }).click()
  state.next = { method: 'DELETE', status: 412, code: 'PROJECT_VERSION_CONFLICT', change: state => { state.members.get(fixtureId(1))[0].etag = fixtureTag('pm-v1', 901) } }
  await page.getByRole('dialog').getByRole('button', { name: 'Remove member' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0); await expect(page.getByRole('button', { name: 'Remove Synthetic Manager', exact: true })).toBeVisible()
  expect(state.calls.filter(call => call.method === 'DELETE').length).toBe(1)
  await page.getByRole('button', { name: 'Remove Synthetic Manager', exact: true }).click(); await page.getByRole('dialog').getByRole('button', { name: 'Remove member' }).click()
  await expect(page.getByText('No members match this search.')).toBeVisible()
  expect(state.calls.filter(call => call.method === 'DELETE').at(-1).ifMatch).toBe(fixtureTag('pm-v1', 901))
})

for (const status of [403, 404, 503]) test(`${status} resource failure hides private data without global logout`, async ({ page }) => {
  const state = await projectsFixture(page)
  state.next = { method: 'GET', path: '/api/v1/projects/' + fixtureId(1), status, code: status === 503 ? 'PROJECT_UNAVAILABLE' : status === 403 ? 'ACCESS_DENIED' : 'RESOURCE_NOT_FOUND' }
  await page.goto('/projects/' + fixtureId(1)); await expect(page.getByRole('alert')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Synthetic Harbor Project', level: 1 })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  expect(state.calls.some(call => call.path.endsWith('/auth/logout'))).toBe(false)
  await page.getByRole('button', { name: 'Reload latest data' }).click(); await expect(page.getByRole('heading', { name: 'Synthetic Harbor Project', level: 1 })).toBeVisible()
})

test('current Project 401 hides private routes and is revalidated by the session owner', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects'); await expect(page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true })).toBeVisible()
  state.signedIn = false; await page.getByRole('button', { name: 'Refresh Projects' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await expect(page.getByText('Synthetic Harbor Project', { exact: true })).toHaveCount(0)
  expect(state.calls.filter(call => call.path.endsWith('/me')).length).toBeGreaterThan(1)
})

test('CSRF expiry refreshes context without replaying rename and 422 keeps user input', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1)); await page.getByRole('button', { name: 'Rename Project', exact: true }).click(); await page.getByLabel('New Project name').fill('Draft after security expiry')
  state.next = { method: 'PATCH', status: 400, code: 'AUTH_CSRF_INVALID' }
  await page.getByRole('button', { name: 'Save name' }).click(); await expect(page.getByRole('alert')).toContainText('security check expired')
  expect(state.calls.filter(call => call.method === 'PATCH').length).toBe(1); await expect(page.getByLabel('New Project name')).toHaveValue('Draft after security expiry')
  state.next = { method: 'PATCH', status: 422, code: 'PROJECT_VALIDATION_FAILED' }
  await page.getByRole('button', { name: 'Save name' }).click(); await expect(page.getByLabel('New Project name')).toHaveAttribute('aria-invalid', 'true')
  await expect(page.getByLabel('New Project name')).toHaveValue('Draft after security expiry')
})

test('completion conflict explains how to fulfill open orders', async ({ page }) => {
  const state = await projectsFixture(page)
  await page.goto('/projects/' + fixtureId(1))
  const complete = page.getByRole('button', { name: 'Complete Project', exact: true })
  await complete.click()
  state.next = { method: 'POST', path: '/api/v1/projects/' + fixtureId(1) + '/complete', status: 409, code: 'PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS' }
  await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion' }).click()
  await expect(page.getByRole('alert')).toContainText('Complete all outstanding purchase order deliveries before completing this project.')
  await expect(complete).toBeVisible()
  expect(state.projects[0].status).toBe('ACTIVE')
  expect(state.calls.filter(call => call.path.endsWith('/complete'))).toHaveLength(1)
  await complete.click()
  await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion' }).click()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
})

test('a stale completion closes confirmation and needs a fresh deliberate confirmation', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1))
  await page.getByRole('button', { name: 'Complete Project', exact: true }).click()
  state.next = { method: 'POST', path: '/api/v1/projects/' + fixtureId(1) + '/complete', status: 409, code: 'PROJECT_VERSION_CONFLICT', change: state => { state.projects[0].etag = fixtureTag('p-v1', 990) } }
  await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0); await expect(page.getByRole('button', { name: 'Complete Project', exact: true })).toBeVisible()
  expect(state.calls.filter(call => call.path.endsWith('/complete')).length).toBe(1)
  await page.getByRole('button', { name: 'Complete Project', exact: true }).click(); await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion' }).click()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  expect(state.calls.filter(call => call.path.endsWith('/complete')).at(-1).body.expectedProjectRevision).toBe(fixtureTag('p-v1', 990).slice(1, -1))
})

test('a late private response after logout cannot invalidate or expose content to another account', async ({ page }) => {
  const state = await projectsFixture(page); let release; let started
  const ready = new Promise(resolve => { started = resolve }); const held = new Promise(resolve => { release = resolve }); let intercepted = false
  state.before = async ({ url, method, error }) => {
    if (url.pathname !== '/api/v1/projects' || method !== 'GET' || intercepted) return false
    intercepted = true; started(); await held
    try { await error(401, 'AUTH_REQUIRED') } catch { /* Cancelled obsolete browser request. */ }
    return true
  }
  await page.goto('/projects'); await ready; await expect(page.getByRole('status')).toContainText('Loading projects')
  await page.getByRole('button', { name: 'Sign out', exact: true }).click(); await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
  state.userId = fixtureId(800); state.roles = ['SITE_ENGINEER']; await signIn(page)
  await expect(page.getByRole('heading', { name: 'Welcome, Synthetic New User' })).toBeVisible(); release()
  await openProjects(page); await expect(page.getByText('No Projects found')).toBeVisible()
  await expect(page.getByText('Synthetic Harbor Project', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
})

test('server permission revocation removes Project data and management controls without a client-only grant', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1)); await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByLabel('New Project name').fill('Unsaved private draft')
  state.next = { method: 'PATCH', status: 403, code: 'ACCESS_DENIED' }
  await page.getByRole('button', { name: 'Save name' }).click(); await expect(page.getByRole('alert')).toContainText('no longer have permission')
  await expect(page.getByRole('heading', { name: 'Synthetic Harbor Project', level: 1 })).toHaveCount(0)
  await expect(page.getByLabel('New Project name')).toHaveCount(0); await expect(page.getByRole('button', { name: 'Complete Project', exact: true })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
})

test('no-op rename preserves its revision and 428 requires a fresh deliberate submit', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects/' + fixtureId(1))
  const original = state.projects[0].etag
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByRole('button', { name: 'Save name' }).click()
  await expect(page.getByText('Project name saved.', { exact: true })).toBeVisible()
  expect(state.projects[0].etag).toBe(original)
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByLabel('New Project name').fill('Draft after missing revision')
  state.next = { method: 'PATCH', status: 428, code: 'PROJECT_PRECONDITION_REQUIRED' }
  const rejected = page.waitForResponse(response => response.request().method() === 'PATCH')
  const refreshed = page.waitForResponse(response => response.request().method() === 'GET' && new URL(response.url()).pathname === '/api/v1/projects/' + fixtureId(1))
  await page.getByRole('button', { name: 'Save name' }).click()
  expect((await rejected).status()).toBe(428)
  expect((await refreshed).status()).toBe(200)
  await expect(page.getByLabel('New Project name')).toHaveValue('Draft after missing revision')
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
  expect(state.calls.filter(call => call.method === 'PATCH')).toHaveLength(2)
  await page.getByRole('button', { name: 'Save name' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Draft after missing revision' })).toBeVisible()
})

test('list permission revocation discards an open creation form and allows explicit recovery', async ({ page }) => {
  const state = await projectsFixture(page); await page.goto('/projects')
  await page.getByRole('button', { name: 'New Project', exact: true }).click()
  await page.getByLabel('Project name', { exact: true }).fill('Unsaved name')
  state.next = { method: 'GET', path: '/api/v1/projects', status: 403, code: 'ACCESS_DENIED' }
  await page.getByRole('button', { name: 'Refresh Projects', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('no longer have permission')
  await expect(page.getByLabel('Project name', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'New Project', exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(page.getByRole('button', { name: 'New Project', exact: true })).toBeEnabled()
})

test('Project create denial discards the open draft and permits explicit recovery', async ({ page }) => {
  const state = await projectsFixture(page)
  await page.goto('/projects')
  const create = page.getByRole('button', { name: 'New Project', exact: true })
  await create.click()
  const name = page.getByLabel('Project name', { exact: true })
  await name.fill('Unsaved name')
  state.next = { method: 'POST', path: '/api/v1/projects', status: 403, code: 'ACCESS_DENIED' }

  await page.getByRole('button', { name: 'Create Project', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('no longer have permission')
  await expect(name).toHaveCount(0)
  await expect(create).toHaveCount(0)
  expect(state.calls.filter(call => call.method === 'POST' && call.path === '/api/v1/projects')).toHaveLength(1)
  expect(state.projects.some(project => project.name === 'Unsaved name')).toBe(false)

  await page.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(create).toBeEnabled()
  await expect(name).toHaveCount(0)
})

for (const variant of ['upper', 'mixed']) test(`${variant} Project deep link accepts canonical backend UUIDs through refresh, actions and history`, async ({ page }) => {
  const state = await projectsFixture(page)
  const projectId = '019a2f32-abcd-7000-8000-abcdefabcdef'
  const old = state.projects[0].projectId
  state.projects[0].projectId = projectId
  const rows = state.members.get(old).map(row => ({ ...row, projectId }))
  state.members.delete(old); state.members.set(projectId, rows)
  const routeId = variant === 'upper' ? projectId.toUpperCase() : projectId.replace(/[af]/g, letter => letter.toUpperCase())
  await page.goto('/projects/' + routeId)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
  await page.reload()
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Harbor Project' })).toBeVisible()
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByLabel('New Project name').fill('Canonical UUID Project')
  await page.getByRole('button', { name: 'Save name' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Canonical UUID Project' })).toBeVisible()
  await page.getByRole('button', { name: 'Add members', exact: true }).click()
  await page.getByRole('button', { name: 'Add Synthetic Person 01', exact: true }).click()
  await page.getByRole('button', { name: 'Remove Synthetic Person 01', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Remove member', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Person 01')
  await page.getByRole('button', { name: 'Complete Project', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion', exact: true }).click()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  await page.getByRole('link', { name: 'Back to Projects' }).click()
  await expect(page).toHaveURL(/\/projects$/)
  await page.goBack()
  await expect(page.getByRole('heading', { level: 1, name: 'Canonical UUID Project' })).toBeVisible()
  await page.reload()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  expect(state.calls.filter(call => call.path.startsWith('/api/v1/projects/')).every(call => call.path.startsWith('/api/v1/projects/' + projectId))).toBe(true)
  expect(state.calls.filter(call => call.method === 'PATCH')).toHaveLength(1)
  expect(state.calls.filter(call => call.path.endsWith('/complete') && call.method === 'POST')).toHaveLength(1)
})

test('Project Gallery and List share one filtered and paged result', async ({ page }) => {
  const state = await projectsFixture(page)
  for (let index = 0; index < 12; index++) state.projects.push({
    ...state.projects[0], projectId: fixtureId(200 + index), name: 'Synthetic Gallery ' + String(index).padStart(2, '0'),
  })
  state.projects.push({
    ...state.projects[0], projectId: fixtureId(300), name: 'Synthetic Gallery completed', status: 'COMPLETED',
  })

  await page.goto('/projects')
  const views = page.getByRole('group', { name: 'Project view' })
  const list = views.getByRole('button', { name: 'List' })
  const gallery = views.getByRole('button', { name: 'Gallery' })
  await expect(list).toHaveAttribute('aria-pressed', 'true')
  await expect(list).toHaveCSS('color', 'rgb(71, 42, 0)')
  await page.getByLabel('Per page', { exact: true }).selectOption('10')
  await page.getByLabel('Status', { exact: true }).selectOption('ACTIVE')
  await page.getByLabel('Name order', { exact: true }).selectOption('desc')
  await page.getByLabel('Search projects', { exact: true }).fill('Gallery')
  await page.getByRole('form', { name: 'Projects filters' }).getByRole('button', { name: 'Search', exact: true }).click()
  await expect(page.getByText('12 Projects available')).toBeVisible()
  await page.getByRole('navigation', { name: 'Projects pagination' }).getByRole('button', { name: 'Next' }).click()
  await expect(page.getByText('Page 2 of 2')).toBeVisible()
  const expected = ['Synthetic Gallery 01', 'Synthetic Gallery 00']
  await expect(page.getByRole('table', { name: 'Projects' }).locator('tbody th')).toHaveText(expected)
  const readCount = state.calls.filter(call => call.method === 'GET' && call.path === '/api/v1/projects').length

  await gallery.focus()
  await page.keyboard.press('Enter')
  await expect(gallery).toHaveAttribute('aria-pressed', 'true')
  await expect(gallery).toHaveCSS('color', 'rgb(71, 42, 0)')
  await expect(gallery).toBeFocused()
  await expect(page.getByRole('list', { name: 'Project gallery' }).getByRole('link')).toHaveText(expected)
  await expect(page.getByText('Page 2 of 2')).toBeVisible()
  await list.click()
  await expect(page.getByRole('table', { name: 'Projects' }).locator('tbody th')).toHaveText(expected)
  await expect(page.getByLabel('Search projects', { exact: true })).toHaveValue('Gallery')
  await expect(page.getByLabel('Status', { exact: true })).toHaveValue('ACTIVE')
  await expect(page.getByLabel('Name order', { exact: true })).toHaveValue('desc')
  await expect(page.getByLabel('Per page', { exact: true })).toHaveValue('10')
  expect(state.calls.filter(call => call.method === 'GET' && call.path === '/api/v1/projects')).toHaveLength(readCount)
})

test('Project breadcrumbs and header actions follow the active page and its permissions', async ({ page }) => {
  const state = await projectsFixture(page)
  await page.goto('/projects')
  const breadcrumb = page.getByRole('navigation', { name: 'Breadcrumb' })
  const current = breadcrumb.locator('[aria-current="page"]')
  const header = page.getByRole('banner')
  await expect(current).toHaveText('Projects')
  await expect(header.getByRole('button', { name: 'New Project' })).toBeVisible()
  await page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true }).click()
  await expect(current).toHaveText('Synthetic Harbor Project')
  await expect(header.getByRole('button', { name: 'Rename Project' })).toBeVisible()
  await expect(header.getByRole('button', { name: 'Complete Project' })).toBeVisible()
  await expect(header.getByRole('button', { name: 'New Project' })).toHaveCount(0)
  await breadcrumb.getByRole('link', { name: 'Projects', exact: true }).click()
  await expect(current).toHaveText('Projects')
  await expect(header.getByRole('button', { name: 'Rename Project' })).toHaveCount(0)

  state.roles = ['SITE_ENGINEER']
  await page.reload()
  await expect(header.getByRole('button', { name: 'New Project' })).toHaveCount(0)
  await page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true }).click()
  await expect(current).toHaveText('Synthetic Harbor Project')
  await expect(page.getByText('You have read-only access to this Project.')).toBeVisible()
  await expect(header.getByRole('button', { name: 'Rename Project' })).toHaveCount(0)
  await expect(header.getByRole('button', { name: 'Complete Project' })).toHaveCount(0)
})

for (const width of [320, 1440]) test(`Project gallery and breadcrumbs support Arabic at ${width}px without excluded API requests`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 })
  await page.addInitScript(() => localStorage.setItem('buildpro.language', 'ar'))
  const state = await projectsFixture(page)
  state.projects[0].name = 'Projects'
  const excluded = []
  page.on('request', request => {
    const path = new URL(request.url()).pathname
    if (/^\/api\/v1\/(admin|images)(?:\/|$)/.test(path)) excluded.push(path)
  })
  await page.goto('/projects')
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  const breadcrumb = page.getByRole('navigation', { name: 'مسار التنقل' })
  await expect(breadcrumb.locator('[aria-current="page"]')).toHaveText('المشاريع')
  const views = page.getByRole('group', { name: 'طريقة عرض المشاريع' })
  await views.getByRole('button', { name: 'معرض' }).click()
  await expect(views.getByRole('button', { name: 'قائمة' })).toHaveAttribute('aria-pressed', 'false')
  const storedTitle = page.getByRole('list', { name: 'معرض المشاريع' }).getByRole('link', { name: 'Projects', exact: true })
  await expect(storedTitle).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
  await storedTitle.click()
  await expect(breadcrumb.locator('[aria-current="page"]')).toHaveText('Projects')
  await expect(breadcrumb.getByRole('link', { name: 'المشاريع', exact: true })).toBeVisible()
  await expect(page.getByRole('banner').getByRole('button', { name: 'إعادة تسمية المشروع' })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
  expect(excluded).toEqual([])
})
