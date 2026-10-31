import assert from 'node:assert/strict'
import { readFile, stat, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { chromium, expect as baseExpect } from '@playwright/test'
import { validDockerFixture } from './docker-fixture-contract.js'

const expect = baseExpect.configure({ timeout: 30_000 })
const origin = process.env.BUILDPRO_LIVE_WEB_ORIGIN
const fixturePath = process.env.BUILDPRO_LIVE_FIXTURE_FILE
assert.equal((await stat(fixturePath)).mode & 0o077, 0)
const fixture = JSON.parse(await readFile(fixturePath, 'utf8'))
assert.equal(validDockerFixture(fixture, process.env), true)
const root = path.dirname(fixturePath)
const sharedPath = path.join(root, 'cross-client.json')
const mode = process.argv[2]
assert.ok(['create', 'verify'].includes(mode))
let browser
let phase = 'trusted browser start'
try {
  browser = await chromium.launch({ headless: true, env: { ...process.env, HOME: process.env.BUILDPRO_DOCKER_BROWSER_HOME } })
  const context = await browser.newContext({ ignoreHTTPSErrors: false, viewport: { width: 1440, height: 1000 } })
  const page = await context.newPage()
  const violations = []
  page.on('request', request => { if (new URL(request.url()).origin !== origin) violations.push('foreign origin') })
  async function login(role, address = '/') {
    await page.goto(origin + address)
    await page.getByLabel('Email address').fill(fixture[role + 'Email'])
    await page.getByLabel('Password', { exact: true }).fill(fixture.password)
    const response = page.waitForResponse(value => value.request().method() === 'POST' && new URL(value.url()).pathname === '/api/v1/auth/login')
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    const actual = await response
    const retry = actual.headers()['retry-after']
    console.log(`HTTP: Docker cross-client login status=${actual.status()}; retry-after-seconds=${/^\d{1,3}$/u.test(retry ?? '') ? retry : 'absent'}`)
    assert.equal(actual.status(), 200)
    await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  }
  async function logout() {
    await page.getByRole('button', { name: 'Sign out', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  }
  const shared = mode === 'create'
    ? { before: `Synthetic React shared ${fixture.integrationRun}`, after: `Synthetic Flutter shared ${fixture.integrationRun}`, managerId: fixture.managerId, buyerId: fixture.buyerId }
    : JSON.parse(await readFile(sharedPath, 'utf8'))
  phase = 'strict manager and organization identity'
  await login('manager', mode === 'verify' ? '/projects/' + shared.id : '/projects')
  const current = await page.evaluate(async () => (await (await fetch('/api/v1/me')).json()).user)
  assert.equal(current.id, fixture.managerId); assert.equal(current.organizationId, fixture.buyerId)
  const cookie = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  assert.ok(cookie?.secure && cookie.httpOnly && cookie.sameSite === 'Lax')
  if (mode === 'create') {
    phase = 'React creates shared database record through actual form'
    await page.getByRole('button', { name: 'New Project', exact: true }).click()
    await page.getByLabel('Project name', { exact: true }).fill(shared.before)
    const created = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/projects')
    await page.getByRole('button', { name: 'Create Project', exact: true }).click()
    const response = await created; assert.equal(response.status(), 201)
    shared.id = (await response.json()).projectId; shared.etag = response.headers().etag
    assert.match(shared.id, /^[0-9a-f-]{36}$/u); assert.match(shared.etag, /^"p-v1\.[A-Za-z0-9_-]{43}"$/u)
    await expect(page.getByRole('heading', { name: shared.before, exact: true })).toBeVisible()
    phase = 'combined Catalog navigation and browser history'
    await page.getByRole('button', { name: 'Material Catalog', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Material catalog', exact: true })).toBeVisible()
    await expect(page.getByText('Read-only view')).toBeVisible()
    await page.getByRole('link', { name: 'Projects', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Projects', exact: true })).toBeVisible()
    await page.goBack()
    await expect(page.getByRole('heading', { name: 'Material catalog', exact: true })).toBeVisible()
    await page.goForward()
    await page.getByRole('link', { name: shared.before, exact: true }).click()
    await page.reload()
    await expect(page.getByRole('heading', { name: shared.before, exact: true })).toBeVisible()
    await writeFile(sharedPath, JSON.stringify(shared), { mode: 0o600, flag: 'wx' })
    await logout()
    console.log('PASS: React form created the shared Project; same identity/organization, Project-Catalog navigation, history and deep-link restore verified.')
  } else {
    phase = 'React observes Flutter update after API and database restarts'
    assert.equal(shared.managerId, fixture.managerId); assert.equal(shared.buyerId, fixture.buyerId)
    await expect(page.getByRole('heading', { name: shared.after, exact: true })).toBeVisible()
    await page.reload()
    await expect(page.getByRole('heading', { name: shared.after, exact: true })).toBeVisible()
    const actual = await page.evaluate(async id => {
      const response = await fetch('/api/v1/projects/' + id, { cache: 'no-store' })
      const body = await response.json()
      return { status: response.status, id: body.projectId, name: body.name, etag: response.headers.get('etag') }
    }, shared.id)
    assert.equal(actual.status, 200); assert.equal(actual.id, shared.id); assert.equal(actual.name, shared.after)
    assert.notEqual(actual.etag, shared.etag)
    const oldCsrf = await page.evaluate(async () => (await (await fetch('/api/v1/auth/csrf')).json()).requestToken)
    await logout()
    await expect(page.getByRole('heading', { name: shared.after, exact: true })).toHaveCount(0)
    phase = 'cross-organization denial and stale CSRF identity binding'
    await login('foreign', '/projects/' + shared.id)
    await expect(page.getByRole('heading', { name: shared.after, exact: true })).toHaveCount(0)
    const denied = await page.evaluate(async ({ id, token }) => ({
      read: (await fetch('/api/v1/projects/' + id)).status,
      write: (await fetch('/api/v1/projects', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token }, body: JSON.stringify({ name: 'Synthetic stale identity request' }) })).status,
    }), { id: shared.id, token: oldCsrf })
    assert.ok([403, 404].includes(denied.read)); assert.equal(denied.write, 400)
    await logout(); await login('manager', '/projects/' + shared.id)
    phase = 'React stale revision is rejected after native update'
    const conflict = await page.evaluate(async ({ id, etag }) => {
      const token = (await (await fetch('/api/v1/auth/csrf')).json()).requestToken
      return (await fetch('/api/v1/projects/' + id, { method: 'PATCH', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token, 'If-Match': etag }, body: JSON.stringify({ name: 'Synthetic stale revision request' }) })).status
    }, { id: shared.id, etag: shared.etag })
    assert.equal(conflict, 412)
    assert.deepEqual(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending')), [])
    await logout()
    await writeFile(path.join(root, 'cross-confirmation.json'), JSON.stringify({ id: shared.id, buyerId: fixture.buyerId, reactRevision: shared.etag, observedRevision: actual.etag, refreshedAfterRestarts: true }), { mode: 0o600, flag: 'wx' })
    console.log('PASS: React refreshed the exact Flutter-updated Docker Project after restarts; organization denial, CSRF identity binding, stale ETag and logout isolation verified.')
  }
  assert.deepEqual(violations, [])
} catch {
  console.error(`FAIL: Docker cross-client verification at ${phase}; credential-bearing diagnostics suppressed.`)
  process.exitCode = 1
} finally { await browser?.close() }
