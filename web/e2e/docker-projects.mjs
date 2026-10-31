import assert from 'node:assert/strict'
import { readFile, stat } from 'node:fs/promises'
import { chromium, expect as baseExpect } from '@playwright/test'
import { validDockerFixture } from './docker-fixture-contract.js'

// No mocked routes, TLS exceptions, screenshots of credentials, traces or call-log output.
const expect = baseExpect.configure({ timeout: 30000 })
const statuses = []
const origin = process.env.BUILDPRO_LIVE_WEB_ORIGIN
const profile = process.env.BUILDPRO_DOCKER_BROWSER_PROFILE
const fixturePath = process.env.BUILDPRO_LIVE_FIXTURE_FILE
const artifacts = process.env.BUILDPRO_LIVE_ARTIFACTS
assert.equal(new URL(origin).protocol, 'https:'); assert.equal(new URL(origin).hostname, 'localhost')
assert.equal((await stat(fixturePath)).mode & 0o077, 0)
const fixture = JSON.parse(await readFile(fixturePath, 'utf8'))
assert.equal(validDockerFixture(fixture, process.env), true)
let phase = 'trusted browser launch'
let context
try {
  context = await chromium.launchPersistentContext(profile, { env: { ...process.env, HOME: process.env.BUILDPRO_DOCKER_BROWSER_HOME }, headless: true, ignoreHTTPSErrors: false, viewport: { width: 1440, height: 1000 } })
  const page = await context.newPage()
  for (const old of context.pages()) if (old !== page) await old.close()
  const operations = new Set()
  page.on('response', response => {
    const path = new URL(response.url()).pathname
    if (/^\/api\/v1\/(auth\/(login|logout|csrf)|me|projects(?:\/[0-9a-f-]+)*(?:\/(members|eligible-members|complete))?)$/.test(path)) statuses.push(response.request().method() + ' ' + path.replace(/[0-9a-f]{8}-[0-9a-f-]{27}/g, ':id') + ' ' + response.status())
    if (path.startsWith('/api/v1/projects') && response.status() < 300) {
      operations.add(response.request().method() + ' ' + path.replace(/[0-9a-f]{8}-[0-9a-f-]{27}/g, ':id'))
    }
  })
  async function login(key, path = '/') {
    phase = key + ': sign-in form'
    await page.goto(origin + path)
    await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
    await page.getByLabel('Email address').fill(fixture[key + 'Email'])
    await page.getByLabel('Password', { exact: true }).fill(fixture.password)
    phase = key + ': login submit'
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
    phase = key + ': signed-in route'
  }
  async function logout() {
    const confirmed = page.waitForResponse(response => new URL(response.url()).pathname === '/api/v1/auth/logout' && response.request().method() === 'POST')
    await page.getByRole('button', { name: 'Sign out', exact: true }).click()
    assert.equal((await confirmed).status(), 204)
    await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
    await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
    await expect(page.getByText('Synthetic persisted Project', { exact: true })).toHaveCount(0)
  }
  phase = 'Manager login and empty list'; await login('manager', '/projects')
  await expect(page.getByText('No Projects found')).toBeVisible()
  const cookie = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  assert.ok(cookie?.secure && cookie.httpOnly && cookie.sameSite === 'Lax')
  assert.equal(await page.evaluate(() => document.cookie.includes('__Host-buildpro-session')), false)
  phase = 'create with real server revision'
  await page.getByRole('button', { name: 'New Project', exact: true }).click()
  await page.getByLabel('Project name', { exact: true }).fill('Synthetic real Project')
  const created = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/projects')
  await page.getByRole('button', { name: 'Create Project', exact: true }).click()
  const createResponse = await created; assert.equal(createResponse.status(), 201)
  const project = await createResponse.json(); const projectPath = '/projects/' + project.projectId
  const originalTag = createResponse.headers().etag; assert.match(originalTag, /^"p-v1\.[\w-]{43}"$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic real Project' })).toBeVisible()
  phase = 'rename with exact Project If-Match'
  await page.getByRole('button', { name: 'Rename Project', exact: true }).click()
  await page.getByLabel('New Project name').fill('Synthetic persisted Project')
  const renamed = page.waitForResponse(response => response.request().method() === 'PATCH')
  await page.getByRole('button', { name: 'Save name' }).click()
  const renameResponse = await renamed; assert.equal(renameResponse.status(), 200)
  assert.equal(renameResponse.request().headers()['if-match'], originalTag)
  const renamedTag = renameResponse.headers().etag; assert.notEqual(renamedTag, originalTag)
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic persisted Project' })).toBeVisible()
  phase = 'real eligible selector and membership grants'
  await page.getByRole('button', { name: 'Add members', exact: true }).click()
  for (const name of ['Synthetic Project Engineer', 'Synthetic Project Procurement']) {
    await page.getByRole('button', { name: 'Add ' + name, exact: true }).click()
    await expect(page.getByRole('list', { name: 'Project members', exact: true })).toContainText(name)
  }
  assert.equal(await page.getByText('Synthetic Foreign Manager', { exact: true }).count(), 0)
  assert.equal(await page.getByText('Synthetic Project Supplier', { exact: true }).count(), 0)
  phase = 'visual and overflow evidence with synthetic data'
  for (const width of [320, 390, 768, 1024, 1440]) {
    await page.setViewportSize({ width, height: 1000 })
    const sidebar = page.locator('#primary-sidebar')
    if (width <= 820) await expect(sidebar).toHaveAttribute('inert', '')
    await sidebar.evaluate(async element => { void getComputedStyle(element).transform; await Promise.all(element.getAnimations().map(animation => animation.finished)) })
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth))
    if (artifacts && [320, 1440].includes(width)) await page.screenshot({ path: `${artifacts}/project-${width}.png`, fullPage: true })
  }
  await logout()
  for (const key of ['engineer', 'procurement']) {
    phase = 'real assigned read-only visibility: ' + key
    await login(key, '/projects')
    phase = 'assigned list link: ' + key
    await page.getByRole('link', { name: 'Synthetic persisted Project', exact: true }).click()
    phase = 'read-only detail: ' + key
    await expect(page.getByText('You have read-only access to this Project.')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Rename Project', exact: true })).toHaveCount(0)
    await expect(page.getByRole('heading', { name: 'Project members', exact: true })).toHaveCount(0)
    phase = 'read-only persisted refresh: ' + key
    await page.reload(); await expect(page.getByRole('heading', { name: 'Synthetic persisted Project', level: 1 })).toBeVisible()
    phase = 'read-only logout: ' + key
    await logout()
  }
  for (const key of ['supplier', 'administrator', 'foreign']) {
    phase = 'real resource denial: ' + key
    await login(key, projectPath)
    await expect(page.getByRole('heading', { name: 'Synthetic persisted Project', level: 1 })).toHaveCount(0)
    const status = await page.evaluate(async path => (await fetch('/api/v1' + path, { credentials: 'same-origin', cache: 'no-store', redirect: 'error' })).status, projectPath)
    assert.ok([403, 404].includes(status))
    await logout()
  }
  phase = 'real member removal with exact row ETag'
  await login('manager', projectPath)
  const roster = await page.evaluate(async path => (await fetch('/api/v1' + path + '/members', { credentials: 'same-origin', cache: 'no-store' })).json(), projectPath)
  const engineer = roster.data.find(value => value.userId === fixture.engineerId)
  assert.match(engineer.etag, /^"pm-v1\.[\w-]{43}"$/)
  await page.getByRole('button', { name: 'Remove Synthetic Project Engineer', exact: true }).click()
  const removed = page.waitForResponse(response => response.request().method() === 'DELETE')
  await page.getByRole('dialog').getByRole('button', { name: 'Remove member', exact: true }).click()
  const removeResponse = await removed; assert.equal(removeResponse.status(), 204)
  assert.equal(removeResponse.request().headers()['if-match'], engineer.etag)
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Project Engineer')
  phase = 'real completion and completed membership administration'
  await page.getByRole('button', { name: 'Complete Project', exact: true }).click()
  const completed = page.waitForResponse(response => new URL(response.url()).pathname.endsWith('/complete'))
  await page.getByRole('dialog').getByRole('button', { name: 'Confirm completion' }).click()
  const completeResponse = await completed; assert.equal(completeResponse.status(), 200)
  assert.deepEqual(completeResponse.request().postDataJSON(), { expectedProjectRevision: renamedTag.slice(1, -1) })
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Rename Project', exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Add members', exact: true }).click()
  await page.getByRole('button', { name: 'Add Synthetic Project Engineer', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).toContainText('Synthetic Project Engineer')
  await page.getByRole('button', { name: 'Remove Synthetic Project Engineer', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Remove member', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Project members', exact: true })).not.toContainText('Synthetic Project Engineer')
  phase = 'persisted refresh and private storage checks'; await page.reload()
  await expect(page.getByText('This Project is completed. Its business details are read-only.')).toBeVisible()
  assert.deepEqual(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending')), [])
  assert.deepEqual(await page.evaluate(() => Object.keys(sessionStorage)), [])
  await logout(); await login('engineer', '/projects')
  phase = 'removed Engineer loses real list and deep-link access'
  await expect(page.getByText('No Projects found')).toBeVisible()
  await page.goto(origin + projectPath)
  await expect(page.getByRole('alert')).toContainText('unavailable or outside your access')
  await expect(page.getByRole('heading', { name: 'Synthetic persisted Project', level: 1 })).toHaveCount(0)
  await logout()
  // Retire only this scenario's remaining Procurement grant using the approved
  // API, so the subsequent native read-only UI cannot select an older Project.
  // The completed Project and all original assertions remain intact.
  phase = 'owned completed-Project test grant cleanup'
  await login('manager', projectPath)
  const cleanupStatus = await page.evaluate(async ({ projectPath, userId }) => {
    const roster = await (await fetch('/api/v1' + projectPath + '/members')).json()
    const member = roster.data.find(value => value.userId === userId)
    if (!member) return 0
    const token = (await (await fetch('/api/v1/auth/csrf')).json()).requestToken
    return (await fetch('/api/v1' + projectPath + '/members/' + userId, { method: 'DELETE', headers: { 'X-CSRF-TOKEN': token, 'If-Match': member.etag } })).status
  }, { projectPath, userId: fixture.procurementId })
  assert.equal(cleanupStatus, 204)
  await logout()
  assert.equal(operations.size, 9)
  console.log('PASS: 9 real Project operations; Manager create/rename/member add/remove/completion/persisted refresh; Engineer/Procurement scope; Supplier/Admin/foreign denial; removed-member denial; 5 responsive widths; HttpOnly cookie/CSRF; verified TLS; no private browser storage.')
} catch {
  console.error(`FAIL: real Project Web check at phase: ${phase}. Credential-bearing diagnostics suppressed.`)
  console.error('Safe HTTP metadata: ' + statuses.slice(-8).join('; '))
  process.exitCode = 1
} finally { await context?.close() }
