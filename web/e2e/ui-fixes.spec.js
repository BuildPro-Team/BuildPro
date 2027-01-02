import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const page1 = rows => ({ data: rows, page: { number: 1, size: 25, totalItems: rows.length, totalPages: 1 } })
const primary = page => page.getByRole('navigation', { name: 'Primary navigation' })
const currentDestination = page => primary(page).locator('[aria-current="page"]')
// The shared fixture treats a truthy result as handled; fulfilment itself resolves to undefined.
const handledBy = handler => async context => (await handler(context)) !== false

test('mobile sign-in action is visible without scrolling and desktop keeps the panel on the end side', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await projectsFixture(page, { signedIn: false })
  await page.goto('/')
  const submit = page.getByRole('button', { name: 'Sign in', exact: true })
  await expect(submit).toBeVisible()
  const box = await submit.boundingBox()
  expect(box.y + box.height).toBeLessThanOrEqual(844)
  expect(await page.evaluate(() => scrollY)).toBe(0)

  await page.setViewportSize({ width: 1440, height: 900 })
  const panel = await page.getByRole('region', { name: 'Account access' }).boundingBox()
  const context = await page.getByRole('region', { name: 'BuildPro' }).boundingBox()
  expect(panel.x).toBeGreaterThan(context.x)
})

test('catalog tabs expose tab semantics, associated panels and arrow-key navigation', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['SITE_ENGINEER'] })
  state.before = handledBy(({ url, json }) => {
    if (url.pathname === '/api/v1/materials') return json(page1([{ materialId: fixtureId(901), materialCategoryId: fixtureId(902),
      materialCategoryName: 'Aggregates', name: 'Limestone', defaultUnit: 'kg', specification: null }]))
    if (url.pathname === '/api/v1/material-categories') return json(page1([{ materialCategoryId: fixtureId(902), name: 'Aggregates' }]))
    return false
  })
  await page.goto('/catalog')
  const tablist = page.getByRole('tablist', { name: 'Catalog sections' })
  const materials = tablist.getByRole('tab', { name: 'Materials' })
  const categories = tablist.getByRole('tab', { name: 'Categories' })
  await expect(materials).toHaveAttribute('aria-selected', 'true')
  await expect(materials).toHaveAttribute('tabindex', '0')
  await expect(categories).toHaveAttribute('tabindex', '-1')
  const panelId = await materials.getAttribute('aria-controls')
  await expect(page.locator(`#${panelId}`)).toHaveAttribute('role', 'tabpanel')
  await expect(page.getByRole('tabpanel', { name: 'Materials' })).toBeVisible()

  await materials.focus()
  await page.keyboard.press('ArrowRight')
  await expect(categories).toBeFocused()
  await expect(categories).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('tabpanel', { name: 'Categories' })).toBeVisible()
  await expect(page.getByRole('tabpanel', { name: 'Materials' })).toBeHidden()
  await page.keyboard.press('ArrowRight')
  await expect(materials).toBeFocused()
  await page.keyboard.press('End')
  await expect(categories).toBeFocused()
  await page.keyboard.press('Home')
  await expect(materials).toHaveAttribute('aria-selected', 'true')
})

test('buyer quotation routes mark Projects as current', async ({ page }) => {
  await projectsFixture(page, { roles: ['PROCUREMENT_OFFICER'] })
  for (const path of [`/rfqs/${fixtureId(501)}/quotations`, `/quotations/${fixtureId(502)}`]) {
    await page.goto(path)
    await expect(currentDestination(page)).toHaveText(['Projects'])
  }
})

test('supplier quotation workspace marks RFQ Invitations as current', async ({ page }) => {
  await projectsFixture(page, { roles: ['SUPPLIER'] })
  await page.goto(`/supplier/rfqs/${fixtureId(501)}/quotations`)
  await expect(currentDestination(page)).toHaveText(['RFQ Invitations'])
})

for (const width of [390, 1440]) {
  test(`RFQ links provide 44x44 CSS pixel touch targets at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    // The shared RFQ list (`.rfq-link`) serves mixed-role sessions; Procurement-Officer-only sessions use the RFQ workspace.
    const state = await projectsFixture(page, { roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] })
    state.before = handledBy(({ url, json }) => url.pathname === `/api/v1/projects/${fixtureId(1)}/rfqs`
      ? json({ ...page1([{ rfqId: fixtureId(601), title: 'A', currencyCode: 'ILS', status: 'DRAFT',
        submissionDeadline: new Date(Date.now() + 86400000).toISOString() }]), canCreate: false })
      : false)
    await page.goto(`/projects/${fixtureId(1)}/rfqs`)
    const links = page.locator('main a.rfq-link')
    // The back link renders before the RFQ list loads; wait for the list link so the count is not racy.
    await expect(links.nth(1)).toBeVisible()
    expect(await links.count()).toBeGreaterThanOrEqual(2)
    for (const box of await links.evaluateAll(nodes => nodes.map(node => node.getBoundingClientRect().toJSON()))) {
      expect(box.width).toBeGreaterThanOrEqual(44)
      expect(box.height).toBeGreaterThanOrEqual(44)
    }
  })
}
