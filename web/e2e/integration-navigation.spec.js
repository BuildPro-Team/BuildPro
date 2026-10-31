import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

test('explicit account smoke entry preserves authenticated Project deep-link restoration', async ({ page }) => {
  await projectsFixture(page, { signedIn: false })
  async function login() {
    await page.getByLabel('Email address').fill('manager@buildpro.test')
    await page.getByLabel('Password', { exact: true }).fill('synthetic-browser-password')
    const response = page.waitForResponse(value => new URL(value.url()).pathname === '/api/v1/auth/login')
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    expect((await response).status()).toBe(200)
  }
  await page.goto('/projects/' + fixtureId(1))
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await login()
  await expect(page.getByRole('heading', { name: 'Synthetic Harbor Project', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: /^Welcome,/ })).toHaveCount(0)
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
  await page.goto('/')
  await login()
  await expect(page.getByRole('heading', { name: 'Welcome, Synthetic Manager', exact: true })).toBeVisible()
  await expect(page).toHaveURL('https://buildpro.test/')
})

test('anonymous UI during pending logout does not establish server revocation', async ({ page }) => {
  const state = await projectsFixture(page)
  let release
  const pending = new Promise(resolve => { release = resolve })
  await page.route('https://buildpro.test/api/v1/auth/logout', async route => {
    await pending
    state.signedIn = false
    await route.fulfill({ status: 204, headers: { 'Set-Cookie': '__Host-buildpro-session=; Secure; HttpOnly; SameSite=Lax; Path=/; Max-Age=0' } })
  })
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Welcome, Synthetic Manager', exact: true })).toBeVisible()
  try {
    await page.getByRole('button', { name: 'Sign out', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
    // This is the old live helper's return boundary, before the server responds.
    expect(await page.evaluate(async () => (await fetch('/api/v1/me')).status)).toBe(200)
    expect(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending'))).toBe('1')
    const response = page.waitForResponse(value => value.request().method() === 'POST' && new URL(value.url()).pathname === '/api/v1/auth/logout')
    release()
    expect((await response).status()).toBe(204)
    await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
    expect(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending'))).toBeNull()
    expect(await page.evaluate(async () => (await fetch('/api/v1/me')).status)).toBe(401)
  } finally { release() }
})
