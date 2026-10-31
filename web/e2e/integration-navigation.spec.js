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
