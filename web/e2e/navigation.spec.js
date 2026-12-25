import { expect, test } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const primary = page => page.getByRole('navigation', { name: 'Primary navigation' })
const menu = page => page.getByRole('button', { name: 'Toggle navigation' })
const drawer = page => page.getByRole('dialog', { name: 'Workspace navigation' })
const currentDestination = page => primary(page).locator('[aria-current="page"]')
const pageHeading = (page, name) => page.getByRole('heading', { level: 1, name })

const rolesAndDestinations = [
  [['MANAGER'], ['Dashboard', 'Projects', 'Material Catalog', 'Purchase Orders', 'Deliveries']],
  [['PROCUREMENT_OFFICER'], ['Dashboard', 'Projects', 'Material Catalog', 'Find Suppliers', 'Purchase Orders', 'Deliveries']],
  [['SITE_ENGINEER'], ['Dashboard', 'Projects', 'Material Catalog', 'Deliveries']],
  [['SUPPLIER'], ['Dashboard', 'Material Catalog', 'Supplier Catalog', 'Material Listings', 'RFQ Invitations', 'Purchase Orders', 'Deliveries']],
  [['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER'], ['Dashboard', 'Projects', 'Material Catalog', 'Find Suppliers', 'Purchase Orders', 'Deliveries']],
  [['SYSTEM_ADMINISTRATOR'], []],
]

for (const [roles, destinations] of rolesAndDestinations) {
  test(`primary navigation shows the implemented destinations for ${roles.join(' + ')}`, async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 })
    await projectsFixture(page, { roles })
    await page.goto('/')
    const expected = ['Account', ...destinations, 'Notifications']
    if (destinations.length) expected.push('Messages')
    await expect(primary(page).locator('li')).toHaveText(expected)
    await expect(currentDestination(page)).toHaveText('Account')
    if (roles.includes('SUPPLIER')) {
      await expect(primary(page).getByRole('link', { name: 'Purchase Orders' })).toHaveAttribute('href', '/supplier/purchase-orders')
      await expect(primary(page).getByRole('link', { name: 'Deliveries' })).toHaveAttribute('href', '/supplier/deliveries')
    }
  })
}

test('direct unauthorized URLs keep the existing account redirect and Project denial', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['SYSTEM_ADMINISTRATOR'] })
  await page.goto('/catalog')
  await expect(page).toHaveURL('https://buildpro.test/')
  await expect(pageHeading(page, /Welcome/)).toBeVisible()
  await expect(primary(page).getByRole('button', { name: 'Material Catalog' })).toHaveCount(0)

  await page.goto('/projects')
  await expect(pageHeading(page, 'Project access unavailable')).toBeVisible()
  await expect(primary(page).getByRole('link', { name: 'Projects' })).toHaveCount(0)
  expect(state.calls.filter(call => /\/api\/v1\/(materials|material-categories|projects)(?:\/|$)/.test(call.path))).toEqual([])
})

test('an order fulfillment route marks only Deliveries as current', async ({ page }) => {
  await projectsFixture(page)
  await page.goto(`/purchase-orders/${fixtureId(1)}/deliveries`)
  await expect(pageHeading(page, 'Order fulfillment')).toBeVisible()
  await expect(currentDestination(page)).toHaveText(['Deliveries'])
})

test('platform-only users cannot load the new operational workspaces', async ({ page }) => {
  const state = await projectsFixture(page, { roles: ['SYSTEM_ADMINISTRATOR'] })
  const id = fixtureId(1)
  for (const path of [`/projects/${id}/approvals`, `/projects/${id}/material-requests/new`, `/rfqs/${id}/purchase-orders/new`]) {
    await page.goto(path)
    await expect(pageHeading(page, /unavailable/i)).toBeVisible()
  }
  expect(state.calls.filter(call => /^\/api\/v1\/(projects|material-requests|rfqs|purchase-orders|admin|images)(?:\/|$)/.test(call.path))).toEqual([])
})

for (const width of [390, 768, 1024, 1440]) {
  test(`navigation fits its layout and focuses the Projects heading at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 850 })
    await projectsFixture(page, { roles: ['MANAGER', 'PROCUREMENT_OFFICER'] })
    await page.goto('/')
    if (width <= 820) {
      const trigger = menu(page)
      await expect(trigger).toHaveAttribute('aria-controls', 'primary-sidebar')
      await expect(trigger).toHaveAttribute('aria-expanded', 'false')
      const size = await trigger.boundingBox()
      expect(size.width).toBeGreaterThanOrEqual(44)
      expect(size.height).toBeGreaterThanOrEqual(44)
      await trigger.click()
      await expect(drawer(page)).toBeVisible()
      await expect(page.locator('.menu-button')).toHaveAttribute('aria-expanded', 'true')
      const close = drawer(page).getByRole('button', { name: 'Close navigation' })
      const closeSize = await close.boundingBox()
      expect(closeSize.width).toBeGreaterThanOrEqual(44)
      expect(closeSize.height).toBeGreaterThanOrEqual(44)
      expect(await close.evaluate(button => {
        const brandText = button.parentElement.querySelector('small')
        return brandText.getBoundingClientRect().right <= button.getBoundingClientRect().left
      })).toBe(true)
      await expect(close).toBeFocused()
    } else {
      await expect(menu(page)).toBeHidden()
    }
    await expect(primary(page).getByRole('link', { name: 'Projects' })).toBeVisible()
    expect(await primary(page).locator('.nav-link').evaluateAll(links =>
      links.every(link => link.scrollWidth <= link.clientWidth && link.scrollHeight <= link.clientHeight),
    )).toBe(true)
    await primary(page).getByRole('link', { name: 'Projects' }).click()
    await expect(drawer(page)).toHaveCount(0)
    await expect(pageHeading(page, 'Projects')).toBeFocused()
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
  })
}

test('compact navigation restores the trigger on dismissal and focuses destinations through history', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  await projectsFixture(page)
  await page.goto('/')
  await menu(page).focus()
  await page.keyboard.press('Enter')
  const close = drawer(page).getByRole('button', { name: 'Close navigation' })
  await expect(close).toBeFocused()
  await expect(close).toHaveCSS('outline-style', 'solid')
  await expect(page.locator('.shell-content')).toHaveAttribute('inert', '')
  await page.keyboard.press('Shift+Tab')
  await expect(drawer(page).getByRole('link', { name: 'Messages' })).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(close).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(menu(page)).toBeFocused()

  await menu(page).click()
  await page.mouse.click(375, 120)
  await expect(menu(page)).toBeFocused()

  await menu(page).click()
  await close.click()
  await expect(menu(page)).toBeFocused()

  await menu(page).click()
  await primary(page).getByRole('button', { name: 'Account' }).click()
  await expect(menu(page)).toBeFocused()

  await menu(page).click()
  await primary(page).getByRole('link', { name: 'Projects' }).click()
  await expect(pageHeading(page, 'Projects')).toBeFocused()
  await menu(page).click()
  await expect(currentDestination(page)).toHaveText('Projects')

  await page.goBack()
  await expect(drawer(page)).toHaveCount(0)
  await expect(pageHeading(page, /Welcome|Synthetic Manager/)).toBeFocused()
  await page.goForward()
  await expect(pageHeading(page, 'Projects')).toBeFocused()
  await expect(drawer(page)).toHaveCount(0)
  await menu(page).click()
  await expect(currentDestination(page)).toHaveText('Projects')
})

test('resizing moves focus away from compact or desktop controls that disappear', async ({ page }) => {
  await page.setViewportSize({ width: 820, height: 850 })
  await projectsFixture(page)
  await page.goto('/')
  await menu(page).click()
  await expect(drawer(page).getByRole('button', { name: 'Close navigation' })).toBeFocused()

  await page.setViewportSize({ width: 821, height: 850 })
  await expect(drawer(page)).toHaveCount(0)
  await expect(currentDestination(page)).toBeFocused()
  await expect(page.locator('.shell-content')).not.toHaveAttribute('inert', '')

  const projects = primary(page).getByRole('link', { name: 'Projects' })
  await projects.focus()
  await page.setViewportSize({ width: 820, height: 850 })
  await expect(menu(page)).toBeFocused()
  await expect(menu(page)).toHaveAttribute('aria-expanded', 'false')

  await page.setViewportSize({ width: 1024, height: 850 })
  await expect(currentDestination(page)).toBeFocused()
})

for (const moveFocus of [false, true]) {
  test(`Project detail heading ${moveFocus ? 'respects a deliberate focus change' : 'receives focus when it loads'}`, async ({ page }) => {
    const state = await projectsFixture(page)
    let releaseDetail
    const pendingDetail = new Promise(resolve => { releaseDetail = resolve })
    state.before = async ({ url }) => {
      if (url.pathname === `/api/v1/projects/${fixtureId(1)}`) await pendingDetail
      return false
    }
    await page.goto('/projects')
    await page.getByRole('link', { name: 'Synthetic Harbor Project', exact: true }).click()
    await expect(page.getByRole('main')).toBeFocused()
    const signOut = page.getByRole('button', { name: 'Sign out' })
    if (moveFocus) await signOut.focus()
    releaseDetail()
    const heading = pageHeading(page, 'Synthetic Harbor Project')
    await expect(heading).toBeVisible()
    await expect(moveFocus ? signOut : heading).toBeFocused()
  })
}

for (const width of [1024, 1440]) test(`desktop sidebar starts as a labelled icon rail and can expand at ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 })
  await projectsFixture(page, { roles: ['MANAGER', 'PROCUREMENT_OFFICER'] })
  await page.goto('/')
  const sidebar = page.locator('#primary-sidebar')
  const expand = page.getByRole('button', { name: 'Expand navigation sidebar' })
  await expect(expand).toHaveAttribute('aria-pressed', 'true')
  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(68)
  await expect(primary(page).locator('li')).toHaveText(['Account', 'Dashboard', 'Projects', 'Material Catalog', 'Find Suppliers', 'Purchase Orders', 'Deliveries', 'Notifications', 'Messages'])

  await expand.focus()
  await page.keyboard.press('Enter')
  const collapse = page.getByRole('button', { name: 'Collapse navigation sidebar' })
  await expect(collapse).toBeFocused()
  await expect(collapse).toHaveAttribute('aria-pressed', 'false')
  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(240)
  await page.keyboard.press('Space')
  await expect(expand).toBeFocused()
  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(68)

  await primary(page).getByRole('link', { name: 'Projects' }).click()
  await expect(pageHeading(page, 'Projects')).toBeFocused()
  await expect(expand).toHaveAttribute('aria-pressed', 'true')
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
})
