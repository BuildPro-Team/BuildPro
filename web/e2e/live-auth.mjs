import { readFile, stat } from 'node:fs/promises'
import assert from 'node:assert/strict'
import { firefox } from '@playwright/test'

// Explicit opt-in real API/browser check. Supply only disposable synthetic fixtures.
// The private profile must trust the local test CA; certificate checks stay enabled.
const origin = process.env.BUILDPRO_LIVE_WEB_ORIGIN
const profile = process.env.BUILDPRO_LIVE_FIREFOX_PROFILE
const fixturePath = process.env.BUILDPRO_LIVE_FIXTURE_FILE
if (!origin || !profile || !fixturePath) throw new Error('Configure the isolated HTTPS origin, trusted test profile and private synthetic fixture file.')
const url = new URL(origin)
assert.equal(url.protocol, 'https:'); assert.equal(url.hostname, 'localhost')
const info = await stat(fixturePath)
assert.equal(info.mode & 0o077, 0, 'Synthetic fixture permissions must be owner-only.')
const fixture = JSON.parse(await readFile(fixturePath, 'utf8'))
assert.equal(fixture.disposableDatabase, 'buildpro_test_clients18')
let phase = 'launch'
const context = await firefox.launchPersistentContext(profile, { headless: true, ignoreHTTPSErrors: false, viewport: { width: 1280, height: 900 } })
try {
  const page = await context.newPage()
  for (const old of context.pages()) if (old !== page) await old.close()
  phase = 'anonymous navigation'; await page.goto(origin)
  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
  phase = 'real login'
  await page.getByLabel('Email address').fill(fixture.email)
  await page.getByLabel('Password', { exact: true }).fill(fixture.password)
  const loginResponse = page.waitForResponse(response => new URL(response.url()).pathname === '/api/v1/auth/login')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  const response = await loginResponse; assert.equal(response.status(), 200)
  const body = await response.json(); assert.equal('sessionToken' in body, false)
  await page.getByRole('heading', { name: /^Welcome,/ }).waitFor()
  phase = 'cookie and storage checks'
  const cookie = (await context.cookies()).find(value => value.name === '__Host-buildpro-session')
  assert.ok(cookie?.secure && cookie.httpOnly && cookie.sameSite === 'Lax' && cookie.path === '/')
  assert.equal(await page.evaluate(() => document.cookie.includes('__Host-buildpro-session')), false)
  assert.deepEqual(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending')), [])
  phase = 'real restore'; await page.reload(); await page.getByRole('heading', { name: /^Welcome,/ }).waitFor()
  const other = await context.newPage(); await other.goto(origin); await other.getByRole('heading', { name: /^Welcome,/ }).waitFor()
  phase = 'real logout'; await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
  await other.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
  await other.reload(); await other.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
  assert.equal(await other.getByRole('button', { name: 'Retry sign-out' }).count(), 0)
  phase = 'revoked-cookie replay'; await context.addCookies([cookie]); await page.reload()
  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
  assert.equal(await page.getByRole('heading', { name: /^Welcome,/ }).count(), 0)
  console.log('PASS: real HTTPS Web login/CSRF/HttpOnly cookie, restoration, logout and revoked-cookie replay; TLS verification enabled.')
} catch {
  // Playwright call logs can contain fill() arguments. Never print them for live credentials.
  console.error(`FAIL: real Web verification at phase: ${phase}. Credential-bearing diagnostics suppressed.`)
  process.exitCode = 1
} finally { await context.close() }
