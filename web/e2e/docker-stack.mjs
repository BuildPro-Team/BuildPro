import { readFile, mkdir } from 'node:fs/promises'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import assert from 'node:assert/strict'
import { chromium } from '@playwright/test'

// No traces, screenshots, HARs, request logs or exception call logs with credentials.
const repo = fileURLToPath(new URL('../../', import.meta.url))
const root = path.join(repo, '.buildpro/docker')
const values = Object.fromEntries((await readFile(path.join(root, '.env'), 'utf8')).trim().split('\n').map(line => line.split(/=(.*)/s).slice(0, 2)))
const origin = `https://localhost:${values.BUILDPRO_HTTPS_PORT}`
const fixture = JSON.parse(await readFile(path.join(root, 'demo-identity.json'), 'utf8'))
const identity = fixture.graduationAccounts?.procurementOfficer ?? fixture
const browserHome = path.join(root, 'browser-home')
const database = path.join(browserHome, '.pki/nssdb')
await mkdir(database, { recursive: true, mode: 0o700 })
execFileSync('certutil', ['-N', '--empty-password', '-d', `sql:${database}`], { stdio: 'ignore' })
execFileSync('certutil', ['-A', '-d', `sql:${database}`, '-n', 'BuildPro isolated Docker CA', '-t', 'C,,', '-i', path.join(root, 'ca.crt')], { stdio: 'ignore' })
let browser
let phase = 'trusted browser launch'
try {
  browser = await chromium.launch({ headless: true, env: { ...process.env, HOME: browserHome } })
  const context = await browser.newContext({ ignoreHTTPSErrors: false })
  const page = await context.newPage()
  const violations = []
  page.on('request', request => { if (new URL(request.url()).origin !== origin) violations.push('unexpected origin') })
  phase = 'HTTPS SPA and deep links'
  const response = await page.goto(`${origin}/projects/01900000-0000-7000-8000-000000000001`)
  assert.equal(response.status(), 200)
  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
  phase = 'CSRF and Origin negative checks'
  const negative = await page.evaluate(async () => {
    const response = await fetch('/api/v1/auth/login', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: 'negative@buildpro.test', password: 'noncredential' }),
    })
    return response.status
  })
  assert.equal(negative, 400)
  phase = 'actual React login'
  // This smoke checks account/cookie persistence from the account root.
  // Preserve Project deep-link restoration in the Project/integration tests.
  await page.goto(origin)
  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
  await page.getByLabel('Email address').fill(identity.email)
  await page.getByLabel('Password', { exact: true }).fill(identity.password)
  const login = page.waitForResponse(response => new URL(response.url()).pathname === '/api/v1/auth/login')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  const loginResponse = await login
  assert.equal(loginResponse.status(), 200)
  const loggedInUser = (await loginResponse.json()).user
  const verifyIdentity = async () => {
    await page.getByRole('button', { name: 'Sign out', exact: true }).waitFor()
    const actual = await page.evaluate(async () => {
      const response = await fetch('/api/v1/me', { cache: 'no-store' })
      if (!response.ok) return null
      const { user } = await response.json()
      return { id: user.id, roles: user.roles }
    })
    assert.ok(actual && actual.id === loggedInUser.id && actual.roles.join(',') === loggedInUser.roles.join(','))
  }
  await verifyIdentity()
  phase = 'Project and Catalog integration through Docker HTTPS'
  const projectsRead = page.waitForResponse(response =>
    response.request().method() === 'GET' && new URL(response.url()).pathname === '/api/v1/projects')
  await page.getByRole('link', { name: 'Projects', exact: true }).click()
  assert.equal((await projectsRead).status(), 200)
  await page.getByRole('heading', { name: 'Projects', exact: true, level: 1 }).waitFor()
  const catalogRead = page.waitForResponse(response =>
    response.request().method() === 'GET' && new URL(response.url()).pathname === '/api/v1/materials')
  await page.getByRole('button', { name: 'Material Catalog', exact: true }).click()
  assert.equal((await catalogRead).status(), 200)
  await page.getByRole('heading', { name: /^Material catalog$/i, level: 1 }).waitFor()
  await page.getByRole('button', { name: 'Create material', exact: true }).waitFor()
  await page.getByRole('button', { name: 'Account', exact: true }).click()
  await verifyIdentity()
  phase = 'secure cookies and storage'
  const cookie = (await context.cookies()).find(cookie => cookie.name === '__Host-buildpro-session')
  assert.ok(cookie?.httpOnly && cookie.secure && cookie.sameSite === 'Lax' && cookie.path === '/')
  assert.equal(cookie.domain, 'localhost')
  assert.equal(await page.evaluate(() => document.cookie.includes('__Host-buildpro')), false)
  assert.deepEqual(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending')), [])
  assert.equal(await page.evaluate(async () => 'sessionToken' in await (await fetch('/api/v1/me')).json()), false)
  const csrf = await page.evaluate(async () => (await (await fetch('/api/v1/auth/csrf')).json()).requestToken)
  phase = 'API recreation preserves current cookie and antiforgery keys'
  execFileSync('python3', [path.join(repo, 'scripts/docker/stack.py'), 'persistence'], { stdio: 'ignore', timeout: 300000 })
  assert.equal(await page.evaluate(async () => (await fetch('/api/v1/me')).status), 200)
  // Use the PRE-restart token: success proves actual antiforgery decryption after recreation.
  assert.equal(await page.evaluate(async token => (await fetch('/api/v1/auth/logout', {
    method: 'POST', headers: { 'X-CSRF-TOKEN': token },
  })).status, csrf), 204)
  await page.reload()
  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
  phase = 'actual React logout and revoked-cookie replay'
  await page.getByLabel('Email address').fill(identity.email)
  await page.getByLabel('Password', { exact: true }).fill(identity.password)
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await verifyIdentity()
  const replay = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  const logoutResponse = page.waitForResponse(response => {
    const url = new URL(response.url())
    return response.request().method() === 'POST' &&
      url.origin === origin && url.pathname === '/api/v1/auth/logout'
  })
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  assert.equal((await logoutResponse).status(), 204)
  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
  await page.getByRole('button', { name: 'Sign in', exact: true }).and(page.locator(':enabled')).waitFor()
  assert.equal(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending')), null)
  assert.equal(await page.evaluate(async () => (await fetch('/api/v1/me', { cache: 'no-store' })).status), 401)
  await context.addCookies([replay])
  await page.reload()
  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
  assert.equal(await page.evaluate(async () => (await fetch('/api/v1/me', { cache: 'no-store' })).status), 401)
  assert.deepEqual(violations, [])
  console.log('PASS: actual Docker React HTTPS/deep-link/login/CSRF/cookie/restore/logout/replay; verified TLS, same origin, live DB and pre-restart CSRF token.')
} catch {
  console.error(`FAIL: Docker browser verification at ${phase}; private browser diagnostics suppressed.`)
  process.exitCode = 1
} finally { await browser?.close() }
