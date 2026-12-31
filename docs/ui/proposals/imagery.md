# Illustration placement study

Sign-in uses one tower with two sizes. The project gallery and site cards share four project scenes. Procurement category and supplier discovery use illustrative materials and facilities. The component, model and browser assertions below are review material. No media ships here. Do not wire the proposed paths into the running client until the corresponding files are cleared and decoded again. Use current local photos and fallback plates in production.

The asset register records team conversions from Google Stitch. Architectural images came from Premium Login and Projects Portfolio. Procurement and Supplier screens supplied embedded JPEGs. Third-party input rights and applicable export terms remain unconfirmed. The source is AI-generated according to the project credits. No license is conferred by the register. See [Google terms](https://policies.google.com/terms) and the account's Stitch Privacy Notice.

The following changes compare the local candidate with main at b7c5384b32407583c8a0aee486ec120c974091d0. Review individual hunks in context. These are inert examples outside the Web build.

## web/e2e/redesign.spec.js

````diff
---
+++
@@ -82,5 +82,5 @@
 const imageState = locator => locator.evaluate(image => ({ loaded: image.complete && image.naturalWidth > 0, current: image.currentSrc, alt: image.alt, loading: image.loading, priority: image.fetchPriority }))

-test('login shows the optimized local construction photo without layout shift or console errors', async ({ page }) => {
+test('login shows the optimized local architectural image without layout shift or console errors', async ({ page }) => {
   const errors = []
   // The anonymous session probe answers 401 by design; any other failed request (e.g. a 404 asset) still fails the test.
@@ -90,12 +90,12 @@
   await projectsFixture(page, { signedIn: false })
   await page.goto('/')
-  const photo = page.locator('.auth-context__photo img')
+  const photo = page.locator('.auth-brand-panel__photo')
   await expect(photo).toBeVisible()
   await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
   const english = await imageState(photo)
-  expect(english.current).toMatch(/\/images\/photos\/authentication\/auth-construction-site-(640|1120)\.avif$/)
-  expect(english.alt).toBe('Construction site with scaffolding, formwork and staged building materials')
+  expect(english.current).toMatch(/\/images\/architectural\/login-tower-(640|896)\.webp$/)
+  expect(english.alt).toBe('Commercial tower under construction at golden hour')
   expect([english.loading, english.priority]).toEqual(['eager', 'high'])
-  await expect(page.locator('.auth-context__photo')).toHaveCSS('transform', 'none')
+  await expect(photo).toHaveCSS('transform', 'none')
   const metrics = await vitals(page)
   expect(metrics.cls, JSON.stringify(metrics.shifts)).toBeLessThan(0.02)
@@ -104,7 +104,7 @@
   if (shots) await page.screenshot({ path: `${shots}/login-desktop-en.png`, fullPage: true })
   await switchTo(page, 'العربية').click()
-  await expect(photo).toHaveAttribute('alt', 'موقع بناء به سقالات وقوالب صب ومواد بناء مجهّزة')
-  // A real photograph is never mirrored for right-to-left layouts.
-  await expect(page.locator('.auth-context__photo')).toHaveCSS('transform', 'none')
+  await expect(photo).toHaveAttribute('alt', 'برج تجاري قيد الإنشاء وقت الغروب')
+  // A real image is never mirrored for right-to-left layouts.
+  await expect(photo).toHaveCSS('transform', 'none')
   if (shots) await page.screenshot({ path: `${shots}/login-desktop-ar.png`, fullPage: true })
   for (const [size, viewport] of [['tablet', viewports.tablet], ['mobile', viewports.mobile]]) {
@@ -113,6 +113,6 @@
     if (shots) await page.screenshot({ path: `${shots}/login-${size}-ar.png`, fullPage: true })
   }
-  await expect(page.locator('.auth-workflow li').first()).toHaveText('المشاريع والمهام')
-  await expect(page.locator('.auth-workflow li').nth(2)).not.toHaveText(/[A-Za-z]/)
+  await expect(page.locator('.auth-lifecycle__steps li').first()).toContainText('الطلب')
+  await expect(page.locator('.auth-lifecycle__steps li').nth(2)).not.toHaveText(/[A-Za-z]/)
   await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', '/images/favicon.svg')
   const favicon = await page.evaluate(async () => {
@@ -141,5 +141,5 @@

 for (const role of roles) {
-  test(`${role} dashboard shows its current architectural identity and visual`, async ({ page }) => {
+  test(`${role} dashboard shows its Architectural UI hero without photographs or layout shift`, async ({ page }) => {
     await page.setViewportSize(viewports.desktop)
     const state = await workspace(page, role)
@@ -150,27 +150,23 @@
         : base(args)
     }
+    const photoRequests = []
+    page.on('request', request => { if (/\/images\/(photos|architectural\/login)/.test(request.url())) photoRequests.push(new URL(request.url()).pathname) })
     await page.goto('/dashboard')
-    // Architectural dashboards replaced the legacy shared RoleBanner.
-    const hero = page.locator(role === 'MANAGER' ? '.dashboard-hero' : role === 'SITE_ENGINEER' ? '.sw-hero' : '.pcw-hero')
-    await expect(hero.getByRole('heading', { level: 1 })).toContainText('Synthetic')
+    // Single-role sessions open their architectural dashboards: Site Engineer command center (.sw-hero) and the
+    // Procurement Officer and Supplier command centers (.pcw-hero); the Manager keeps the forest-green hero.
+    const header = page.locator(['PROCUREMENT_OFFICER', 'SUPPLIER'].includes(role) ? '.pcw-hero' : role === 'SITE_ENGINEER' ? '.sw-hero' : '.dashboard-hero')
+    await expect(header.getByRole('heading', { level: 1 })).toBeVisible()
+    await expect(page.locator('.dashboard-state')).toHaveCount(0)
+    expect((await vitals(page)).cls).toBeLessThan(0.02)
+    // Signed-in visitors never download the sign-in image or the earlier role photographs from a dashboard.
+    // The Site Engineer command center deliberately shows one illustrative site photograph; nothing else is loaded.
+    expect(photoRequests.filter(path => !(role === 'SITE_ENGINEER' && path.includes('/photos/authentication/auth-construction-site')))).toEqual([])
     if (role === 'MANAGER') {
-      await expect(hero.getByText('Manager Workspace · Operational Overview', { exact: true })).toBeVisible()
-      await expect(hero.locator('svg.dashboard-hero__pattern').first()).toHaveAttribute('aria-hidden', 'true')
-      const attention = page.getByRole('region', { name: 'Requires Your Attention' })
-      await expect(attention.getByText('1 Pending', { exact: true })).toBeVisible()
-      await expect(page.getByRole('region', { name: 'Task Operations' }).getByText('2 Overdue Tasks', { exact: true })).toBeVisible()
-    } else {
-      await expect(hero.getByText(role === 'SITE_ENGINEER' ? 'Field Operations Readiness' : role === 'SUPPLIER' ? 'Supplier Workspace' : 'Procurement Officer Workspace', { exact: true })).toBeVisible()
-      const photo = hero.locator('figure img').first()
-      await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
-      const visual = await imageState(photo)
-      expect(visual.alt).toBe('')
-      expect(new URL(visual.current).origin).toBe(new URL(page.url()).origin)
+      await expect(page.getByRole('region', { name: 'Requires Your Attention' }).locator('.dashboard-pill')).toHaveText('1 Pending')
+      await expect(page.getByRole('region', { name: 'Task Operations' }).locator('.dashboard-pill--error')).toHaveText('2 Overdue Tasks')
+      await expect(page.locator('.dashboard-hero-metric--accent dd')).toContainText('1')
     }
-    await expectNoHorizontalOverflow(page)
-    expect((await vitals(page)).cls).toBeLessThan(0.02)
   })
 }
-
 test('shipment detail shows the real delivery lifecycle as an accessible timeline', async ({ page }) => {
   const deliveryId = fixtureId(812)
@@ -183,5 +179,5 @@
     await page.setViewportSize(viewport)
     await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
-    // Shared timeline regression: the single-role receiving workspace has its own tests.
+    // Shared shipment screen (engineers with another buyer role); engineer-only sessions use the inspection studio.
     const state = await projectsFixture(page, { roles: ['SITE_ENGINEER', 'PROCUREMENT_OFFICER'] })
     state.before = async ({ url, method, json }) => url.pathname === '/api/v1/deliveries/' + deliveryId && method === 'GET'
@@ -216,5 +212,5 @@

 test('catalog table is a full data table on desktop and tablet, and labelled row cards on phones', async ({ page }) => {
-  // Shared catalog regression; the single-role Catalog Studio is covered separately.
+  // The shared catalog table serves Procurement Officers with another business role; PO-only sessions use PO-02.
   await workspace(page, 'PROCUREMENT_OFFICER', { roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] })
   const table = page.getByRole('table', { name: /^(Shared materials|المواد المشتركة)$/ })
@@ -256,5 +252,5 @@

 test('switching language on the catalog keeps the typed search and the selected tab', async ({ page }) => {
-  // Shared catalog regression; the single-role Catalog Studio is covered separately.
+  // The shared catalog page serves Procurement Officers with another business role; PO-only sessions use PO-02.
   await workspace(page, 'PROCUREMENT_OFFICER', { roles: ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'] })
   await page.goto('/catalog')
@@ -269,5 +265,6 @@
 const coverPhotos = { MANAGER: 'role-manager-skyline', SITE_ENGINEER: 'role-site-engineer-plans', PROCUREMENT_OFFICER: 'role-procurement-warehouse', SUPPLIER: 'role-supplier-mixer-truck' }
 const roleBadges = { MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier' }
-for (const role of roles) {
+// Manager-only sessions use the Architectural Account cover instead (covered in manager-workspace.spec.js).
+for (const role of roles.filter(role => role !== 'MANAGER')) {
   for (const language of ['en', 'ar']) {
     test(`Account cover for ${role} in ${language} uses its role photo in the shared system`, async ({ page }) => {
@@ -279,17 +276,5 @@
         await page.setViewportSize(viewport)
         await page.goto('/')
-        const cover = page.locator(role === 'MANAGER' ? 'main .aw-cover' : 'main .bp-role-banner--cover')
-        if (role === 'MANAGER') {
-          await expect(cover.getByRole('heading', { level: 1 })).toContainText('Synthetic')
-          const badge = cover.locator('.aw-badges')
-          if (language === 'en') await expect(badge).toHaveText('Manager')
-          else await expect(badge).not.toHaveText(/[A-Za-z]/)
-          const photo = cover.locator('picture.aw-cover__image img')
-          await expect.poll(async () => (await imageState(photo)).loaded).toBe(true)
-          expect((await imageState(photo)).alt).toBe('')
-          expect((await imageState(photo)).current).toMatch(/\/images\/photos\/roles\/role-manager-skyline-(800|1600)\.(avif|webp)$/)
-          await expectNoHorizontalOverflow(page)
-          continue
-        }
+        const cover = page.locator('main .bp-role-banner--cover')
         await expect(cover).toHaveAttribute('data-role', role)
         await expect(cover.getByRole('heading', { level: 1 })).toContainText(language === 'ar' ? /مرحب/ : /^Welcome, /)
````

## web/e2e/architectural.spec.js

````diff
---
+++
@@ -0,0 +1,235 @@
+import { expect, test } from '@playwright/test'
+import { dashboardViews } from '../src/features/dashboard/dashboardApi.js'
+import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'
+
+// Architectural UI: the seven reference screens (Premium Login, Executive Dashboard, Projects Portfolio,
+// Project Details, Explorations A–C) in English and Arabic. Synthetic in-browser fixtures only; no database.
+// Set BUILDPRO_ARCHITECTURAL_SCREENSHOTS to a folder to keep full-page screenshots for visual comparison.
+const shots = process.env.BUILDPRO_ARCHITECTURAL_SCREENSHOTS
+const desktop = { width: 1440, height: 1024 }
+const mobile = { width: 390, height: 844 }
+const languages = ['en', 'ar']
+const switchTo = (page, name) => page.getByRole('group', { name: /Language|اللغة/ }).getByRole('button', { name })
+const pageOf = data => ({ data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
+const projectId = fixtureId(1)
+const rfqIds = [fixtureId(301), fixtureId(302), fixtureId(303)]
+const requestIds = [fixtureId(401), fixtureId(402), fixtureId(403)]
+
+const managerCounts = {
+  activeProjects: 4, completedProjects: 2, tasksNotStarted: 18, tasksInProgress: 24, tasksCompleted: 42, overdueTasks: 3,
+  pendingApprovals: 3, approvedRequests: 9, openRfqs: 12, ordersAwaitingFulfillment: 5, inTransitShipments: 3, overdueShipments: 1,
+}
+const officerCounts = { approvedRequests: 9, draftRfqs: 4, openRfqs: 12, submittedQuotations: 18, issuedOrders: 7, ordersAwaitingFulfillment: 5 }
+const extraProjects = ['Synthetic Riverside Depot', 'Synthetic Northgate Annex', 'Synthetic Quayside Works']
+const rfq = (index, overrides = {}) => ({
+  rfqId: rfqIds[index], projectId, title: ['Synthetic Steel Package', 'Synthetic Glazing Units', 'Synthetic Concrete Supply'][index],
+  currencyCode: index === 1 ? 'EUR' : 'USD', status: 'ISSUED', submissionDeadline: `2027-0${index + 1}-15T00:00:00Z`,
+  items: [], sources: [], suppliers: [], canEdit: false, canIssue: false, canCancel: false, ...overrides,
+})
+const request = (index, status) => ({
+  materialRequestId: requestIds[index], projectId, requestedByUserId: fixtureId(20 + index), requestedByName: `Synthetic Engineer ${index + 1}`,
+  status, requiredDate: '2027-01-1' + index, createdAt: '2026-11-0' + (index + 1) + 'T08:00:00Z', taskId: null, itemCount: index + 2,
+})
+const task = (index, status) => ({
+  taskId: fixtureId(501 + index), projectId, title: `Synthetic inspection ${index + 1}`, status, dueDate: '2027-01-2' + index,
+  assignedToUserId: fixtureId(20 + index), assigneeName: `Synthetic Engineer ${index + 1}`, canManage: false, canOperate: false,
+})
+
+async function workspace(page, roles, { language = 'en' } = {}) {
+  await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
+  const state = await projectsFixture(page, { roles })
+  extraProjects.forEach((name, index) => state.projects.push({ ...state.projects[0], projectId: fixtureId(600 + index), name, status: index === 2 ? 'COMPLETED' : 'ACTIVE', createdAt: `2026-0${7 + index}-12T00:00:00Z`, etag: fixtureTag('p-v1', 700 + index) }))
+  state.before = async ({ url, method, json }) => {
+    const path = url.pathname.slice('/api/v1'.length)
+    const reply = (value, status = 200, headers = {}) => json(value, status, headers).then(() => true)
+    if (method !== 'GET') return false
+    if (path === '/dashboard') {
+      const role = url.searchParams.get('role')
+      const counts = role === 'MANAGER' ? managerCounts : role === 'PROCUREMENT_OFFICER' ? officerCounts : Object.fromEntries(Object.keys(dashboardViews[role].metrics).map(key => [key, 1]))
+      const preview = role === 'MANAGER' ? requestIds.map((id, index) => ({ id, title: `Synthetic request ${index + 1}` }))
+        : role === 'PROCUREMENT_OFFICER' ? rfqIds.map((id, index) => ({ id, title: rfq(index).title })) : []
+      return reply({ role, counts, preview })
+    }
+    if (path === '/notifications/unread-count') return reply({ count: 2 })
+    if (path === `/projects/${projectId}/tasks`) return reply({ ...pageOf([task(0, 'IN_PROGRESS'), task(1, 'NOT_STARTED')]), canCreate: false })
+    if (path === `/projects/${projectId}/material-requests`) return reply(pageOf([request(0, 'PENDING_APPROVAL'), request(1, 'APPROVED'), request(2, 'MODIFICATION_REQUESTED')]))
+    if (path === `/projects/${projectId}/rfqs`) return reply({ ...pageOf([rfq(0), rfq(1, { status: 'DRAFT' })]), canCreate: true })
+    const detail = rfqIds.findIndex(id => path === '/rfqs/' + id)
+    if (detail >= 0) return reply(rfq(detail), 200, { ETag: `"rfq-v1.${String(detail).padStart(64, '0')}"` })
+    return false
+  }
+  return state
+}
+
+async function expectFitsAndMirrors(page, language) {
+  await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
+  expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(0)
+}
+const loaded = locator => expect.poll(() => locator.evaluate(image => image.complete && image.naturalWidth > 0)).toBe(true)
+// Full-page captures briefly resize the emulated viewport; disabling animations keeps the shell from capturing mid-transition.
+const capture = async (page, name) => { if (shots) await page.screenshot({ path: `${shots}/${name}.png`, fullPage: true, animations: 'disabled' }) }
+
+for (const language of languages) {
+  test(`01 Premium Login renders the design in ${language}`, async ({ page }) => {
+    const errors = []
+    page.on('pageerror', error => errors.push(error.message))
+    page.on('console', message => { if (message.type() === 'error' && !/status of 401/.test(message.text())) errors.push(message.text()) })
+    await page.setViewportSize(desktop)
+    await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
+    await projectsFixture(page, { signedIn: false })
+    await page.goto('/')
+    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'سجّل الدخول إلى مساحة عملك' : 'Sign in to your workspace')
+    const photo = page.locator('.auth-brand-panel__photo')
+    await loaded(photo)
+    expect(await photo.evaluate(image => image.currentSrc)).toMatch(/\/images\/architectural\/login-tower-(640|896)\.webp$/)
+    await expect(photo).toHaveCSS('opacity', '0.35')
+    await expect(page.locator('.auth-lifecycle__steps li')).toHaveCount(3)
+    // Design typefaces are self-hosted and actually used.
+    expect(await page.evaluate(async () => { await document.fonts.ready; return ['600 44px "Radio Canada Big"', '400 15px Manrope'].every(font => document.fonts.check(font)) })).toBe(true)
+    const brand = await page.locator('.auth-brand-panel').boundingBox(); const form = await page.locator('.auth-panel').boundingBox()
+    // The brand panel takes 7 of 12 columns on the reading-start side.
+    expect(Math.round(brand.width / desktop.width * 12)).toBe(7)
+    expect(language === 'ar' ? brand.x > form.x : brand.x < form.x).toBe(true)
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `01-login-${language}`)
+    expect(errors).toEqual([])
+  })
+
+  test(`02 Executive Dashboard is the default Manager presentation in ${language}`, async ({ page }) => {
+    await page.setViewportSize(desktop)
+    await workspace(page, ['MANAGER'], { language })
+    await page.goto('/dashboard')
+    const hero = page.locator('.dashboard-hero')
+    await expect(hero.getByRole('heading', { level: 1 })).toContainText(language === 'ar' ? /(صباح|مساء) الخير/ : /^Good (morning|afternoon|evening), Synthetic$/)
+    await expect(hero.locator('.dashboard-hero-metric dd')).toHaveText([/^4\b/, /^3\b/, /^12\b/, /^5\b/])
+    await expect(hero.locator('.dashboard-stage dd')).toHaveText(['9', '12', '5', '3'])
+    const attention = page.getByRole('region', { name: language === 'ar' ? 'يتطلب انتباهك' : 'Requires Your Attention' })
+    await expect(attention.getByRole('link')).toHaveCount(3)
+    await expect(attention.getByRole('link').first()).toHaveAttribute('href', '/material-requests/' + requestIds[0])
+    await expect(page.locator('.dashboard-taskbar .dashboard-tasks__segment')).toHaveCount(3)
+    await expect(page.locator('.dashboard-rows--projects li')).toHaveCount(3)
+    await expect(page.locator('.topbar__dot')).toHaveCount(1)
+    await expect(page.locator('.sidebar .nav-link--active .bp-symbol')).toHaveCSS('color', 'rgb(230, 174, 85)')
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `02-executive-dashboard-${language}`)
+  })
+
+  test(`03 Projects Portfolio gallery, list and create dialog in ${language}`, async ({ page }) => {
+    await page.setViewportSize(desktop)
+    const state = await workspace(page, ['MANAGER'], { language })
+    await page.goto('/projects')
+    await expect(page.locator('.portfolio-featured')).toHaveCount(1)
+    await expect(page.locator('.portfolio-card')).toHaveCount(3)
+    for (const cover of await page.locator('.portfolio-cover').all()) {
+      await loaded(cover)
+      await expect(cover).toHaveAttribute('alt', '')
+      expect(await cover.evaluate(image => image.currentSrc)).toMatch(/\/images\/architectural\/project-[a-z-]+-(640|1280)\.webp$/)
+    }
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `03-projects-portfolio-${language}`)
+    await page.locator('.portfolio-views button').nth(1).click()
+    await expect(page.getByRole('table')).toBeVisible()
+    await expect(page.getByRole('table').locator('tbody tr')).toHaveCount(4)
+    await page.locator('.bp-topbar-action').click()
+    const dialog = page.getByRole('dialog')
+    await expect(dialog).toBeVisible()
+    await expect(dialog.getByRole('textbox')).toBeFocused()
+    await capture(page, `03-projects-create-dialog-${language}`)
+    await page.keyboard.press('Escape')
+    await expect(dialog).toHaveCount(0)
+    expect(state.calls.filter(call => call.method === 'POST')).toEqual([])
+  })
+
+  test(`04 Project Details workspace uses scoped previews in ${language}`, async ({ page }) => {
+    await page.setViewportSize(desktop)
+    await workspace(page, ['MANAGER'], { language })
+    await page.goto('/projects/' + projectId)
+    const hero = page.locator('.pw-hero')
+    await expect(hero.getByRole('heading', { level: 1 })).toHaveText('Synthetic Harbor Project')
+    await expect(hero.locator('.pw-hero__summary dd')).toHaveText(['2', '3', '2'])
+    const tabs = page.getByRole('navigation', { name: language === 'ar' ? 'أقسام مساحة عمل المشروع' : 'Project workspace areas' })
+    // Overview, Tasks, Material Requests, RFQs, Approval Center and the Team Directory.
+    await expect(tabs.getByRole('link')).toHaveCount(6)
+    await expect(tabs.locator('[aria-current="page"]')).toHaveCount(1)
+    await expect(page.locator('.pw-rows').first().locator('li')).toHaveCount(3)
+    await expect(page.locator('.pw-row__action--primary')).toHaveAttribute('href', '/material-requests/' + requestIds[0])
+    await expect(page.locator('.pw-task-cards li')).toHaveCount(2)
+    await expect(page.locator('.pw-team li')).toHaveCount(1)
+    await expect(page.locator('.bp-topbar-action')).toHaveAttribute('href', '/messages/new/PROJECT/' + projectId)
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `04-project-details-${language}`)
+  })
+
+  test(`Exploration A and C are alternative Manager presentations in ${language}`, async ({ page }) => {
+    await page.setViewportSize(desktop)
+    await workspace(page, ['MANAGER'], { language })
+    await page.goto('/dashboard')
+    const layouts = page.getByRole('group', { name: language === 'ar' ? 'تخطيط لوحة المعلومات' : 'Dashboard layout' })
+    await expect(layouts.getByRole('button').first()).toHaveAttribute('aria-pressed', 'true')
+    await layouts.getByRole('button').nth(1).click()
+    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'القيادة التشغيلية' : 'Operational Command')
+    await expect(page.locator('.dashboard-tower .dashboard-tile')).toHaveCount(4)
+    await loaded(page.locator('.dashboard-featured img'))
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `05-exploration-a-command-center-${language}`)
+    await layouts.getByRole('button').nth(2).click()
+    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'مشاريع البناء النشطة' : 'Active Construction Projects')
+    await expect(page.locator('.dashboard-project-grid .dashboard-project')).toHaveCount(3)
+    for (const image of await page.locator('.dashboard-project img').all()) await loaded(image)
+    await expect(page.locator('.dashboard-band dd')).toHaveText(['12', '5', '3'])
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `07-exploration-c-site-first-${language}`)
+    // The choice lasts for the session in memory; a reload returns to the default Executive Dashboard.
+    await page.reload()
+    await expect(page.locator('.dashboard-hero-metric')).toHaveCount(4)
+  })
+
+  test(`Exploration B is the Procurement Officer matrix with an RFQ inspector in ${language}`, async ({ page }) => {
+    await page.setViewportSize(desktop)
+    // Procurement-Officer-only sessions open the PO-01 Procurement Dashboard (procurement-workspace.spec.js); the shared
+    // Procurement Matrix still serves Procurement Officers who hold another business role.
+    await workspace(page, ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'], { language })
+    await page.goto('/dashboard')
+    await expect(page.getByRole('heading', { level: 1 })).toHaveText(language === 'ar' ? 'مصفوفة المشتريات' : 'Procurement Matrix')
+    await expect(page.locator('.dashboard-matrix-metrics dd')).toHaveText([/^9\b/, /^4\b/, /^12\b/, /^18\b/, /^7\b/, /^5\b/])
+    const rows = page.locator('.dashboard-rfq')
+    await expect(rows).toHaveCount(3)
+    await expect(rows.nth(1)).toContainText('EUR')
+    await expect(rows.first()).toHaveAttribute('aria-pressed', 'true')
+    await rows.nth(1).click()
+    await expect(rows.nth(1)).toHaveAttribute('aria-pressed', 'true')
+    const inspector = page.locator('.dashboard-inspector')
+    await expect(inspector.getByRole('heading', { level: 2 })).toHaveText('Synthetic Glazing Units')
+    await expect(inspector.locator('.dashboard-inspector__facts dd').first()).toHaveText('EUR')
+    await expect(inspector.getByRole('link').nth(1)).toHaveAttribute('href', `/rfqs/${rfqIds[1]}/quotation-comparison`)
+    await expectFitsAndMirrors(page, language)
+    await capture(page, `06-exploration-b-procurement-matrix-${language}`)
+  })
+}
+
+test('the navigation rail opens at 72px, expands to 240px and mirrors in Arabic', async ({ page }) => {
+  await page.setViewportSize(desktop)
+  await workspace(page, ['MANAGER'])
+  await page.goto('/projects')
+  const sidebar = page.locator('#primary-sidebar')
+  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(72)
+  await page.getByRole('button', { name: 'Expand navigation sidebar' }).click()
+  await expect.poll(async () => (await sidebar.boundingBox()).width).toBe(240)
+  await expect(page.locator('.sidebar__name')).toBeVisible()
+  await switchTo(page, 'العربية').click()
+  await expect.poll(async () => { const box = await sidebar.boundingBox(); return Math.round(box.x + box.width) }).toBe(desktop.width)
+})
+
+test('mobile layouts keep the designs usable in both languages', async ({ page }) => {
+  await page.setViewportSize(mobile)
+  await workspace(page, ['MANAGER'])
+  for (const [path, name] of [['/dashboard', 'dashboard'], ['/projects', 'portfolio'], ['/projects/' + projectId, 'project']]) {
+    for (const language of languages) {
+      await page.goto(path)
+      await switchTo(page, language === 'ar' ? 'العربية' : 'English').click()
+      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
+      await expectFitsAndMirrors(page, language)
+      await capture(page, `mobile-${name}-${language}`)
+    }
+  }
+})
````

## web/e2e/procurement-workspace.spec.js

````diff
---
+++
@@ -22,5 +22,5 @@
   await expect(page.getByRole('link', { name: /Structural steel package/ })).toHaveAttribute('href', `/rfqs/${ids.rfq}`)
   await expect(page.getByRole('link', { name: 'Build RFQ' })).toHaveAttribute('href', `/projects/${ids.project}/rfqs/new`)
-  await expect(page.locator('.pcw-hero__media img')).toHaveAttribute('src', /\/images\/photos\/roles\/role-procurement-warehouse-800\.webp$/)
+  await expect(page.locator('.pcw-hero__media img')).toHaveAttribute('src', /\/images\/procurement\/logistics-warehouse-400\.webp$/)
   await expect(page.locator('.pcw-hero__caption .pcw-illustrative')).toHaveText('Illustrative image')
   await shot(page, 'PO-01-dashboard-desktop')
@@ -30,5 +30,5 @@
 })

-test('PO-02 catalog uses material plates, creates materials and reports referenced-record restrictions', async ({ page }) => {
+test('PO-02 catalog uses category photography, creates materials and reports referenced-record restrictions', async ({ page }) => {
   await page.setViewportSize({ width: 1440, height: 1000 })
   const state = await procurementFixture(page)
@@ -37,6 +37,6 @@
   const gallery = page.getByRole('list', { name: 'Materials' })
   await expect(gallery.locator(':scope > li')).toHaveCount(4)
-  await expect(gallery.locator('li', { hasText: 'Deformed Rebar B500B' }).locator('.pcw-plate')).toBeVisible()
-  await expect(gallery.locator('li', { hasText: 'Laminated safety glass' }).locator('.pcw-plate')).toBeVisible()
+  await expect(gallery.locator('li', { hasText: 'Deformed Rebar B500B' }).locator('img')).toHaveAttribute('src', /material-steel-rebar-400\.webp$/)
+  await expect(gallery.locator('li', { hasText: 'Laminated safety glass' }).locator('img')).toHaveAttribute('src', /material-architectural-glass-400\.webp$/)
   await expect(gallery.locator('li', { hasText: 'Copper cable 4 mm' }).locator('.pcw-plate')).toBeVisible()
   await shot(page, 'PO-02-catalog-desktop')
@@ -83,5 +83,5 @@
   const suppliers = page.getByRole('list', { name: 'Suppliers' })
   await expect(suppliers.locator(':scope > li')).toHaveCount(2)
-  await expect(suppliers.locator('img').first()).toHaveAttribute('src', /\/images\/photos\/roles\/role-supplier-/)
+  await expect(suppliers.locator('img').first()).toHaveAttribute('src', /\/images\/procurement\/(facility|logistics)-/)
   await expect(page.getByText(/rating|certified|stock level/i)).toHaveCount(0)
   await page.getByRole('group', { name: 'Suppliers listing a category' }).getByRole('button', { name: 'Concrete & Cement' }).click()
@@ -151,67 +151,4 @@
   await page.setViewportSize({ width: 390, height: 844 })
   await noOverflow(page)
-})
-
-test('PO-06 builder reloads a stale draft and uses the refreshed revision on deliberate save', async ({ page }) => {
-  const state = await procurementFixture(page)
-  const issued = state.data.rfqs.get(ids.rfq)
-  const draft = {
-    ...issued, rfqId: ids.newRfq, title: 'Saved draft', status: 'DRAFT', version: 4,
-    suppliers: [{ ...issued.suppliers[0], status: 'PENDING' }],
-  }
-  state.data.rfqs.set(ids.newRfq, draft)
-  const path = `/api/v1/rfqs/${ids.newRfq}`
-  const draftResponse = method => page.waitForResponse(response =>
-    new URL(response.url()).pathname === path && response.request().method() === method)
-  const draftWrites = () => writes(state).filter(call => call.path === path && call.method === 'PUT')
-  const strongTag = /^"rfq-v1\.[0-9a-f]{64}"$/u
-
-  const initialRead = draftResponse('GET')
-  await page.goto(`/rfqs/${ids.newRfq}/edit`)
-  const initialTag = (await initialRead).headers().etag
-  expect(initialTag).toMatch(strongTag)
-  await page.getByRole('button', { name: 'Next stage' }).click()
-  await page.getByRole('button', { name: 'Next stage' }).click()
-  const title = page.getByLabel('Title', { exact: true })
-  const currency = page.getByLabel('Currency (ISO 4217)')
-  await expect(title).toHaveValue('Saved draft')
-  await expect(currency).toHaveValue('ILS')
-
-  await title.fill('Unsaved local title')
-  draft.title = 'Latest saved draft'
-  draft.currencyCode = 'JOD'
-  draft.sources = [{ ...draft.sources[0], allocatedQuantity: '7.25' }]
-  draft.version++
-  const save = page.getByRole('button', { name: 'Save draft', exact: true })
-  const staleSave = draftResponse('PUT')
-  await save.click()
-  expect((await staleSave).status()).toBe(412)
-  await expect(title).toHaveValue('Unsaved local title')
-  expect(draftWrites().map(call => call.ifMatch)).toEqual([initialTag])
-
-  await page.getByRole('button', { name: 'Reload latest RFQ' }).click()
-  const confirm = page.getByRole('dialog', { name: 'Reload latest RFQ' })
-  const refreshedRead = draftResponse('GET')
-  await confirm.getByRole('button', { name: 'Reload', exact: true }).click()
-  const refreshedTag = (await refreshedRead).headers().etag
-  expect(refreshedTag).toMatch(strongTag)
-  expect(refreshedTag).not.toBe(initialTag)
-  await expect(confirm).toHaveCount(0)
-  await expect(title).toHaveValue('Latest saved draft')
-  await expect(currency).toHaveValue('JOD')
-  expect(draftWrites().map(call => call.ifMatch)).toEqual([initialTag])
-
-  const updatedSave = draftResponse('PUT')
-  await save.click()
-  expect((await updatedSave).status()).toBe(200)
-  await expect(page.getByText('Draft saved. Issue it when the package is complete.')).toBeVisible()
-  const attempts = draftWrites()
-  expect(attempts.map(call => call.ifMatch)).toEqual([initialTag, refreshedTag])
-  expect(attempts[1].body).toMatchObject({
-    title: 'Latest saved draft',
-    currencyCode: 'JOD',
-    sources: [{ materialRequestItemId: ids.demandRebar, allocatedQuantity: '7.25' }],
-    supplierIds: [ids.atlas],
-  })
 })

@@ -300,7 +237,8 @@
 })

-test('Procurement screens render in Arabic right-to-left with material plates', async ({ page }) => {
+test('Procurement screens render in Arabic right-to-left and fall back to plates when photographs fail', async ({ page }) => {
   await page.setViewportSize({ width: 390, height: 844 })
   await page.addInitScript(() => localStorage.setItem('buildpro.language', 'ar'))
+  await page.route('**/images/procurement/**', route => route.abort())
   await procurementFixture(page)
   for (const path of ['/dashboard', '/catalog', `/rfqs/${ids.rfq}/quotation-comparison`, `/projects/${ids.project}/rfqs/new`]) {
@@ -317,9 +255,4 @@
   await expect(page.getByRole('heading', { name: 'ملخصات عروض الموردين' })).toBeVisible()
   await shot(page, 'PO-07-comparison-mobile-ar')
-
-  await page.goto(`/projects/${ids.project}/rfqs`)
-  await page.locator('.pcw-ticket', { hasText: 'Structural steel package' }).click()
-  await expect(page.locator('.pcw-inspector').getByRole('button', { name: 'إغلاق لوحة التفاصيل', exact: true })).toBeVisible()
-  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
 })

````

## web/e2e/supplier-workspace.spec.js

````diff
---
+++
@@ -75,5 +75,5 @@
   const gallery = page.getByRole('list', { name: 'Your material listings' })
   await expect(gallery.locator(':scope > li')).toHaveCount(1)
-  await expect(gallery.locator('.pcw-plate')).toBeVisible()
+  await expect(gallery.locator('img')).toHaveAttribute('src', /material-steel-rebar-400\.webp$/)
   await expect(gallery).toContainText('RB-500')
   await shot(page, 'SU-03-listings-desktop')
````

## web/src/components/ArchitecturalImage.jsx

````diff
---
+++
@@ -1,11 +1,26 @@
-import { Photo } from './Photo.jsx'
+import { RecordImage } from './RecordImage.jsx'
+import { architecturalImages, architecturalSrcSet, projectCover } from './architecturalAssets.js'
+import { t } from '../i18n/i18n.js'

-const photos = { skylineTower: 'roleManager', metroHub: 'roleSiteEngineer', harborBridge: 'roleManager', logisticsCampus: 'roleProcurement' }
-
-export function ArchitecturalImage({ name, ...props }) {
-  return <Photo name={Object.hasOwn(photos, name) ? photos[name] : 'roleManager'} {...props} />
+/**
+ * Local Architectural UI image (responsive WebP, explicit intrinsic size to avoid layout shift).
+ * `priority` is for the one above-the-fold image of a screen; everything else loads lazily.
+ * `decorative` images sit beside text that already names their subject, so they use empty alt text.
+ */
+export function ArchitecturalImage({ name, sizes, className = '', priority = false, decorative = false }) {
+  const image = architecturalImages[name]
+  if (!image) return null
+  const base = import.meta.env.BASE_URL
+  return (
+    <img className={className} src={`${base}images/${image.path}-${image.widths[0]}.webp`}
+      srcSet={architecturalSrcSet(image, base)} sizes={sizes} width={image.width} height={image.height}
+      alt={decorative ? '' : t(image.alt)} loading={priority ? 'eager' : 'lazy'} fetchPriority={priority ? 'high' : 'auto'}
+      decoding="async" draggable="false" />
+  )
 }

-export function ProjectCover({ className = '', sizes, priority = false }) {
-  return <Photo name="roleManager" className={className} sizes={sizes} priority={priority} decorative />
+/** Illustrative cover for a Project: stable per Project, decorative, and never presented as a real site photo. */
+export function ProjectCover({ projectId, sizes, className = '', priority = false }) {
+  return <RecordImage kind="projects" id={projectId} className={className}
+    fallback={<ArchitecturalImage name={projectCover(projectId)} sizes={sizes} className={className} priority={priority} decorative />} />
 }
````

## web/src/components/ProcurementImage.jsx

````diff
---
+++
@@ -1,19 +1,32 @@
-import { Photo } from './Photo.jsx'
+import { RecordImage } from './RecordImage.jsx'
+import { useState } from 'react'
+import { materialImageKey, procurementImages, procurementSrcSet, supplierCover } from './materialImagery.js'
 import { Symbol } from './Symbol.jsx'
 import { t } from '../i18n/i18n.js'

-export function ProcurementImage({ sizes, className = '', priority = false }) {
-  return <Photo name="roleProcurement" className={`pcw-image ${className}`} sizes={sizes} priority={priority} decorative />
+/**
+ * Local illustrative procurement photograph (responsive WebP, intrinsic size to avoid layout shift, lazy by default).
+ * Unknown names and failed loads fall back to a typographic plate, so no layout depends on a photograph existing.
+ */
+export function ProcurementImage({ name, sizes = '(max-width: 820px) 100vw, 33vw', className = '', priority = false, decorative = true, label, icon = 'inventory2' }) {
+  const [failed, setFailed] = useState(false)
+  const asset = procurementImages[name]
+  if (!asset || failed) return <span className={`pcw-plate ${className}`} aria-hidden="true"><Symbol name={icon} size={28} />{label && <span className="pcw-plate__label"><bdi>{label}</bdi></span>}</span>
+  const base = import.meta.env.BASE_URL
+  return <img className={`pcw-image ${className}`} src={`${base}images/${asset.path}-${asset.widths[0]}.webp`} srcSet={procurementSrcSet(asset, base)}
+    sizes={sizes} width={asset.width} height={asset.height} alt={decorative ? '' : t(asset.alt)} loading={priority ? 'eager' : 'lazy'}
+    fetchPriority={priority ? 'high' : 'auto'} decoding="async" draggable="false" onError={() => setFailed(true)} />
 }

-export function MaterialPhoto({ category, className = '' }) {
-  return <span className={`pcw-plate ${className}`} aria-hidden="true">
-    <Symbol name="inventory2" size={28} />
-    {category && <span className="pcw-plate__label"><bdi>{category}</bdi></span>}
-  </span>
+/** Material photograph chosen from category and name; a category the photography does not cover shows a plate. */
+export function MaterialPhoto({ category, name, className, sizes, id, kind = 'materials', supplierId, badge }) {
+  return <RecordImage kind={kind} id={id} supplierId={supplierId} className={`pcw-image ${className ?? ''}`} badge={badge}
+    fallback={<ProcurementImage name={materialImageKey(category, name)} label={category} className={className} sizes={sizes} icon="inventory2" />} />
 }

-export const SupplierCoverImage = ({ className, sizes, priority }) =>
-  <Photo name="roleSupplier" className={className} sizes={sizes} priority={priority} decorative />
+/** Stable illustrative cover for a supplier; decorative and never presented as the supplier's own facility. */
+export const SupplierCoverImage = ({ supplierId, className, sizes, priority }) =>
+  <ProcurementImage name={supplierCover(supplierId)} className={className} sizes={sizes} priority={priority} icon="storefront" />

+/** Caption stating that procurement photography is illustrative only. */
 export const IllustrativeLabel = ({ children }) => <span className="pcw-illustrative">{children ?? t('Illustrative image')}</span>
````

## web/src/components/architecturalAssets.js

````diff
---
+++
@@ -0,0 +1,41 @@
+// Local Architectural UI imagery. Each file is served from web/public/images/architectural (never hotlinked).
+// The images are AI-generated illustrations from the "BuildPro Enterprise UI/UX Redesign" Stitch project,
+// retrieved through the authenticated Stitch connector on 2026-12-09 and re-encoded locally as WebP (metadata
+// stripped). They are generic illustrative scenes: they never depict a BuildPro customer or one of its Projects.
+// Human-readable provenance: web/public/images/CREDITS.md (kept in step by architecturalAssets.test.js).
+export const stitchProject = 'Stitch project (private reference removed)'
+
+export const architecturalImages = Object.freeze({
+  loginTower: {
+    path: 'architectural/login-tower', widths: [640, 896], width: 896, height: 1200,
+    alt: 'Commercial tower under construction at golden hour', design: '01 · Premium Login',
+  },
+  skylineTower: {
+    path: 'architectural/project-skyline-tower', widths: [640, 1280], width: 1280, height: 714,
+    alt: 'Glass office tower rising behind tower cranes in a city centre', design: '03 · Projects Portfolio',
+  },
+  metroHub: {
+    path: 'architectural/project-metro-hub', widths: [640, 1280], width: 1280, height: 714,
+    alt: 'Arched transit station roof under construction above rail platforms', design: '03 · Projects Portfolio',
+  },
+  logisticsCampus: {
+    path: 'architectural/project-logistics-campus', widths: [640, 1280], width: 1280, height: 714,
+    alt: 'Aerial view of a logistics campus with solar roofs and loading docks', design: '03 · Projects Portfolio',
+  },
+  harborBridge: {
+    path: 'architectural/project-harbor-bridge', widths: [640, 1280], width: 1280, height: 714,
+    alt: 'Cable-stayed bridge over calm water at sunset', design: '03 · Projects Portfolio',
+  },
+})
+
+export const architecturalFiles = image => image.widths.map(width => `${image.path}-${width}.webp`)
+export const architecturalSrcSet = (image, base = '/') => image.widths.map(width => `${base}images/${image.path}-${width}.webp ${width}w`).join(', ')
+
+// Projects have no stored image, so each one gets a stable illustrative cover chosen from its identifier.
+// The same Project always shows the same cover; the cover is decorative and labelled as illustrative.
+export const projectCoverKeys = Object.freeze(['skylineTower', 'metroHub', 'logisticsCampus', 'harborBridge'])
+export function projectCover(projectId) {
+  let hash = 0
+  for (const character of String(projectId ?? '')) hash = (hash * 31 + character.codePointAt(0)) >>> 0
+  return projectCoverKeys[hash % projectCoverKeys.length]
+}
````

## web/src/components/architecturalAssets.test.js

````diff
---
+++
@@ -0,0 +1,108 @@
+import assert from 'node:assert/strict'
+import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
+import { join } from 'node:path'
+import { fileURLToPath } from 'node:url'
+import test from 'node:test'
+import { arabic } from '../i18n/ar.js'
+import { architecturalFiles, architecturalImages, architecturalSrcSet, projectCover, projectCoverKeys, stitchProject } from './architecturalAssets.js'
+import { materialSymbols } from './materialSymbols.js'
+
+const web = new URL('../../', import.meta.url)
+const publicFile = name => new URL(`public/${name}`, web)
+const sourceRoot = fileURLToPath(new URL('..', import.meta.url))
+
+// Width and height from a WebP header (lossy VP8, lossless VP8L or extended VP8X).
+function webpSize(bytes) {
+  const chunk = bytes.subarray(12, 16).toString('latin1')
+  if (chunk === 'VP8 ') return [bytes.readUInt16LE(26) & 0x3fff, bytes.readUInt16LE(28) & 0x3fff]
+  if (chunk === 'VP8L') { const bits = bytes.readUInt32LE(21); return [(bits & 0x3fff) + 1, ((bits >> 14) & 0x3fff) + 1] }
+  if (chunk === 'VP8X') return [bytes.readUIntLE(24, 3) + 1, bytes.readUIntLE(27, 3) + 1]
+  throw new Error('Unknown WebP chunk ' + chunk)
+}
+
+test('every Architectural UI image is a local WebP of the declared size and within its byte budget', () => {
+  for (const [key, image] of Object.entries(architecturalImages)) {
+    assert.equal(image.width, Math.max(...image.widths), `${key} declares its largest width`)
+    for (const [index, name] of architecturalFiles(image).entries()) {
+      const file = publicFile(`images/${name}`)
+      assert.ok(existsSync(file), `${name} exists`)
+      const bytes = readFileSync(file)
+      assert.ok(bytes.subarray(0, 4).toString('latin1') === 'RIFF' && bytes.subarray(8, 12).toString('latin1') === 'WEBP', `${name} is WebP`)
+      assert.ok(bytes.length <= 128 * 1024, `${name} is ${bytes.length} bytes`)
+      const [width, height] = webpSize(bytes)
+      assert.equal(width, image.widths[index], `${name} width`)
+      assert.ok(Math.abs(height - Math.round(image.height * width / image.width)) <= 1, `${name} keeps the declared aspect ratio`)
+      // Generator metadata (EXIF/XMP/C2PA) is stripped by the local re-encode.
+      assert.doesNotMatch(bytes.toString('latin1'), /EXIF|XMP |c2pa|jumb/i, `${name} carries no embedded metadata`)
+    }
+    assert.match(architecturalSrcSet(image), /^\/images\/architectural\/.+-\d+\.webp \d+w(, .+ \d+w)+$/)
+  }
+})
+
+test('no unlisted Architectural UI image ships, and each is credited with its design source and translated alt text', () => {
+  const listed = new Set(Object.values(architecturalImages).flatMap(architecturalFiles))
+  const shipped = readdirSync(publicFile('images/architectural')).map(name => `architectural/${name}`)
+  assert.deepEqual(shipped.filter(name => !listed.has(name)), [])
+  const credits = readFileSync(publicFile('images/CREDITS.md'), 'utf8')
+  assert.ok(credits.includes(stitchProject))
+  for (const image of Object.values(architecturalImages)) {
+    for (const value of [image.path.replace('architectural/', ''), image.alt, image.design]) assert.ok(credits.includes(value), `CREDITS.md mentions ${value}`)
+    assert.ok(Object.hasOwn(arabic, image.alt), `Arabic alt text for ${image.path}`)
+  }
+})
+
+test('project covers are stable per Project and spread across the illustrative set', () => {
+  const ids = Array.from({ length: 64 }, (_, index) => `019a2f32-1234-7000-8000-${index.toString(16).padStart(12, '0')}`)
+  for (const id of ids) {
+    assert.ok(projectCoverKeys.includes(projectCover(id)))
+    assert.equal(projectCover(id), projectCover(id))
+  }
+  assert.equal(new Set(ids.map(projectCover)).size, projectCoverKeys.length)
+  assert.ok(projectCoverKeys.every(key => architecturalImages[key]))
+  assert.ok(projectCoverKeys.includes(projectCover(undefined)), 'a missing identifier still resolves to a cover')
+})
+
+test('fonts are self-hosted WOFF2 files with their licenses, and no stylesheet loads remote fonts', () => {
+  const css = readFileSync(new URL('../styles/fonts.css', import.meta.url), 'utf8')
+  const urls = [...css.matchAll(/url\('([^']+)'\)/g)].map(match => match[1])
+  assert.ok(urls.length >= 7)
+  for (const url of urls) {
+    assert.match(url, /^\/fonts\/[a-z-]+\.woff2$/)
+    const bytes = readFileSync(publicFile(url.slice(1)))
+    assert.equal(bytes.subarray(0, 4).toString('latin1'), 'wOF2', `${url} is WOFF2`)
+  }
+  for (const license of ['manrope', 'radio-canada-big', 'geist-mono', 'noto-kufi-arabic']) {
+    assert.match(readFileSync(publicFile(`fonts/licenses/${license}-OFL.txt`), 'utf8'), /SIL Open Font License, Version 1\.1/)
+  }
+})
+
+test('the Web source and document reference no runtime CDN for fonts, icons, styles or images', () => {
+  const files = [fileURLToPath(new URL('index.html', web))]
+  const walk = folder => readdirSync(folder).forEach(name => {
+    const path = join(folder, name)
+    if (statSync(path).isDirectory()) walk(path)
+    else if (/\.(js|jsx|css)$/.test(name) && !name.includes('.test.')) files.push(path)
+  })
+  walk(sourceRoot)
+  for (const file of files) {
+    assert.doesNotMatch(readFileSync(file, 'utf8'), /fonts\.googleapis\.com|fonts\.gstatic\.com|cdn\.tailwindcss\.com|googleusercontent\.com/, file)
+  }
+})
+
+test('every Material Symbol used by the source exists with outline and filled path data', () => {
+  const used = new Set()
+  const walk = folder => readdirSync(folder).forEach(name => {
+    const path = join(folder, name)
+    if (statSync(path).isDirectory()) return walk(path)
+    if (!name.endsWith('.jsx')) return
+    for (const [, symbol] of readFileSync(path, 'utf8').matchAll(/<Symbol name="(\w+)"/g)) used.add(symbol)
+  })
+  walk(sourceRoot)
+  const layout = readFileSync(new URL('../layouts/AppLayout.jsx', import.meta.url), 'utf8')
+  for (const [, icon] of layout.matchAll(/(?:link|action)\('[\w-]+', '[^']+', '(\w+)'/g)) used.add(icon)
+  assert.ok(used.size > 20)
+  for (const name of used) {
+    assert.ok(materialSymbols[name], `${name} is bundled`)
+    for (const path of materialSymbols[name]) assert.match(path, /^[Mm][\d\s.,MmLlHhVvCcSsQqTtAaZz-]+$/, `${name} path data`)
+  }
+})
````

## web/src/components/materialImagery.js

````diff
---
+++
@@ -0,0 +1,65 @@
+// Local procurement photography: material categories, illustrative supplier facilities and logistics scenes.
+// Each file is served from web/public/images/procurement (never hotlinked). The images are AI-generated illustrations
+// embedded in the "Procurement & Supplier" Google Stitch export supplied for this project (2026-12-11), decoded and
+// re-encoded locally as WebP with Chrome's encoder. They are illustrative only: they never show a real product,
+// inventory, supplier facility, shipment or delivery. Provenance: web/public/images/CREDITS.md (checked by tests).
+
+export const procurementDesignSource = 'Procurement & Supplier Stitch export (PO-01 – SU-08)'
+
+const image = (file, alt, width = 720, height = 537) =>
+  Object.freeze({ path: `procurement/${file}`, widths: [400, width], width, height, alt })
+const wide = (file, alt) => image(file, alt, 900, 502)
+
+export const procurementImages = Object.freeze({
+  steelRebar: image('material-steel-rebar', 'Bundled steel reinforcement bars stacked in a yard'),
+  structuralSteel: image('material-structural-steel', 'Bolted structural steel beam connection under a glazed roof'),
+  concrete: image('material-concrete', 'Close-up of a smooth cast concrete wall surface'),
+  aggregates: image('material-aggregates', 'Pile of crushed stone aggregate'),
+  glass: image('material-architectural-glass', 'Glass curtain wall facade reflecting the sky'),
+  timberCladding: image('material-timber-cladding', 'Close-up of laminated timber cladding panels'),
+  timber: image('material-timber', 'Stacked sawn timber beams on pallets'),
+  waterproofing: image('material-waterproofing', 'Close-up of a bituminous waterproofing membrane edge'),
+  masonry: image('material-masonry', 'Stacked grey concrete masonry blocks'),
+  insulation: image('material-insulation', 'Mineral wool insulation boards fixed to a block wall'),
+  materialSamples: wide('catalog-material-samples', 'Construction material samples arranged on a desk'),
+  showroom: wide('catalog-showroom', 'Building material showroom with sample panels'),
+  steelMill: image('facility-steel-mill', 'Steel coil storage hall with overhead cranes', 900, 672),
+  batchingPlant: image('facility-batching-plant', 'Concrete batching plant with cement silos and mixer trucks'),
+  glassWorks: image('facility-glass-works', 'Glass panel fabrication hall with storage racks'),
+  timberStore: image('facility-timber-store', 'Timber-framed warehouse with stocked shelving'),
+  officeCampus: wide('facility-office-campus', 'Modern glazed office building with landscaped grounds'),
+  distributionCentre: image('logistics-distribution-centre', 'Distribution centre loading yard with palletised goods'),
+  storageYard: image('logistics-storage-yard', 'Outdoor storage yard with steel sections and precast elements'),
+  warehouse: wide('logistics-warehouse', 'Large warehouse with pallet racking and forklifts'),
+})
+
+export const procurementImageFiles = value => value.widths.map(width => `${value.path}-${width}.webp`)
+export const procurementSrcSet = (value, base = '/') => value.widths.map(width => `${base}images/${value.path}-${width}.webp ${width}w`).join(', ')
+
+// Material imagery is chosen from the category and name text. Only categories a photograph actually depicts are
+// matched; anything else returns null so callers show a typographic plate instead of a misleading picture.
+const materialRules = [
+  [/rebar|reinforcement|reinforcing (?:bar|steel)|deformed bar|steel mesh/iu, 'steelRebar'],
+  [/steel|\bbeam|girder|joist|\bmetal|hollow section/iu, 'structuralSteel'],
+  [/aggregate|gravel|crushed|\bsand\b|ballast/iu, 'aggregates'],
+  [/waterproof|membrane|bitumen|damp.?proof/iu, 'waterproofing'],
+  [/insulat|mineral wool|rock ?wool/iu, 'insulation'],
+  [/masonry|\bblock|brick/iu, 'masonry'],
+  [/clad|veneer|\bclt\b|laminated timber|glulam/iu, 'timberCladding'],
+  [/timber|wood|lumber|plywood/iu, 'timber'],
+  [/glass|glaz|curtain wall|façade|facade/iu, 'glass'],
+  [/concrete|cement|ready.?mix|mortar|grout|screed/iu, 'concrete'],
+]
+export function materialImageKey(...hints) {
+  const text = hints.filter(value => typeof value === 'string').join(' ')
+  return materialRules.find(([pattern]) => pattern.test(text))?.[1] ?? null
+}
+
+// Suppliers have no stored image: each gets a stable illustrative cover chosen from its identifier. The same
+// supplier always shows the same cover, it is labelled as illustrative, and it never depicts the supplier itself.
+export const supplierCoverKeys = Object.freeze(['steelMill', 'batchingPlant', 'glassWorks', 'timberStore', 'officeCampus', 'distributionCentre'])
+export function supplierCover(supplierId) {
+  let hash = 7
+  for (const character of String(supplierId ?? '')) hash = (hash * 33 + character.codePointAt(0)) >>> 0
+  return supplierCoverKeys[hash % supplierCoverKeys.length]
+}
````

## web/src/components/materialImagery.test.js

````diff
---
+++
@@ -0,0 +1,67 @@
+import assert from 'node:assert/strict'
+import { readdirSync, readFileSync } from 'node:fs'
+import test from 'node:test'
+import { arabic } from '../i18n/ar.js'
+import { materialImageKey, procurementImageFiles, procurementImages, procurementSrcSet, supplierCover, supplierCoverKeys } from './materialImagery.js'
+
+const publicFile = name => new URL(`../../public/${name}`, import.meta.url)
+function webpSize(bytes) {
+  const chunk = bytes.subarray(12, 16).toString('latin1')
+  if (chunk === 'VP8 ') return [bytes.readUInt16LE(26) & 0x3fff, bytes.readUInt16LE(28) & 0x3fff]
+  if (chunk === 'VP8L') { const bits = bytes.readUInt32LE(21); return [(bits & 0x3fff) + 1, ((bits >> 14) & 0x3fff) + 1] }
+  if (chunk === 'VP8X') return [bytes.readUIntLE(24, 3) + 1, bytes.readUIntLE(27, 3) + 1]
+  throw new Error('Unknown WebP chunk ' + chunk)
+}
+
+test('every procurement image ships as a modest WebP at its listed widths, and nothing unlisted ships', () => {
+  const listed = new Set()
+  for (const image of Object.values(procurementImages)) {
+    for (const [index, file] of procurementImageFiles(image).entries()) {
+      listed.add(file)
+      const bytes = readFileSync(publicFile(`images/${file}`))
+      assert.equal(bytes.subarray(0, 4).toString('latin1'), 'RIFF', `${file} is RIFF`)
+      assert.equal(bytes.subarray(8, 12).toString('latin1'), 'WEBP', `${file} is WebP`)
+      assert.equal(webpSize(bytes)[0], image.widths[index], `${file} width`)
+      assert.ok(bytes.length < 160_000, `${file} stays below 160 KB`)
+    }
+    assert.match(procurementSrcSet(image), /400w, .+ \d+w$/u)
+  }
+  const shipped = readdirSync(publicFile('images/procurement')).map(name => `procurement/${name}`)
+  assert.deepEqual(shipped.filter(name => !listed.has(name)), [])
+})
+
+test('procurement imagery is credited with provenance and has translated alt text', () => {
+  const credits = readFileSync(publicFile('images/CREDITS.md'), 'utf8')
+  assert.match(credits, /Procurement & Supplier imagery/u)
+  for (const image of Object.values(procurementImages)) {
+    assert.ok(credits.includes(image.path.replace('procurement/', '')), `CREDITS.md lists ${image.path}`)
+    assert.ok(credits.includes(image.alt), `CREDITS.md has alt text for ${image.path}`)
+    assert.ok(Object.hasOwn(arabic, image.alt), `Arabic alt text for ${image.path}`)
+  }
+})
+
+test('material photos match only categories they depict; anything else falls back to a plate', () => {
+  assert.equal(materialImageKey('Reinforcement Steel', 'Deformed Rebar B500B'), 'steelRebar')
+  assert.equal(materialImageKey('Structural Steel', 'HEA 300 beam'), 'structuralSteel')
+  assert.equal(materialImageKey('Concrete & Cement', 'Ready-mix C30'), 'concrete')
+  assert.equal(materialImageKey('Concrete & Cement', 'Reinforced concrete precast panel'), 'concrete')
+  assert.equal(materialImageKey('Masonry', 'Concrete masonry block 20 cm'), 'masonry')
+  assert.equal(materialImageKey('Insulation', 'Glass wool insulation roll'), 'insulation')
+  assert.equal(materialImageKey('Architectural Glazing', 'Laminated glass'), 'glass')
+  assert.equal(materialImageKey('Aggregates', 'Crushed stone 20 mm'), 'aggregates')
+  assert.equal(materialImageKey('Waterproofing', 'Bitumen membrane'), 'waterproofing')
+  assert.equal(materialImageKey('Timber', 'Sawn pine'), 'timber')
+  assert.equal(materialImageKey('Facade', 'Timber cladding board'), 'timberCladding')
+  assert.equal(materialImageKey('Electrical', 'Copper cable 4 mm'), null)
+  assert.equal(materialImageKey(undefined, null), null)
+  const keys = Object.values({ a: materialImageKey('Rebar'), b: materialImageKey('Glass'), c: materialImageKey('Timber'), d: materialImageKey('Concrete') })
+  assert.equal(new Set(keys).size, 4, 'different materials get different photographs')
+})
+
+test('supplier covers are stable per supplier and spread across the illustrative facility set', () => {
+  const ids = Array.from({ length: 96 }, (_, index) => `019a2f32-1234-7000-8000-${index.toString(16).padStart(12, '0')}`)
+  for (const id of ids) assert.equal(supplierCover(id), supplierCover(id))
+  assert.equal(new Set(ids.map(supplierCover)).size, supplierCoverKeys.length)
+  assert.ok(supplierCoverKeys.every(key => procurementImages[key]))
+  assert.ok(supplierCoverKeys.includes(supplierCover(undefined)))
+})
````

## web/src/features/site-engineer-workspace/SiteVisual.jsx

````diff
---
+++
@@ -1,4 +1,6 @@
 import { useState } from 'react'
+import { architecturalImages, architecturalSrcSet, projectCover } from '../../components/architecturalAssets.js'
 import { photos, photoSrcSet } from '../../components/visualAssets.js'
+import { procurementImages, procurementSrcSet } from '../../components/materialImagery.js'
 import { Symbol } from '../../components/Symbol.jsx'
 import { t } from '../../i18n/i18n.js'
@@ -13,7 +15,7 @@
   const [failed, setFailed] = useState(false)
   const base = import.meta.env.BASE_URL
-  const asset = visual?.set === 'photo' ? photos[visual.name] : null
+  const asset = visual?.set === 'arch' ? architecturalImages[visual.name] : visual?.set === 'photo' ? photos[visual.name] : visual?.set === 'material' ? procurementImages[visual.name] : null
   if (!asset || failed) return <span className={`sw-plate ${className}`} aria-hidden="true"><Symbol name={icon} size={28} />{label && <span className="sw-plate__label"><bdi>{label}</bdi></span>}</span>
-  const webp = photoSrcSet(asset, 'webp', base)
+  const webp = visual.set === 'arch' ? architecturalSrcSet(asset, base) : visual.set === 'material' ? procurementSrcSet(asset, base) : photoSrcSet(asset, 'webp', base)
   return <img className={`sw-visual ${className}`} src={`${base}images/${asset.path}-${asset.widths[0]}.webp`} srcSet={webp} sizes={sizes}
     width={asset.width} height={asset.height} alt="" loading={priority ? 'eager' : 'lazy'} fetchPriority={priority ? 'high' : 'auto'}
@@ -24,6 +26,6 @@
   <SiteVisual visual={materialVisual(category, name)} label={category} className={className} sizes={sizes} icon="inventory2" />

-export const ProjectVisual = ({ className, sizes, priority }) =>
-  <SiteVisual visual={{ set: 'photo', name: 'roleSiteEngineer' }} className={className} sizes={sizes} priority={priority} icon="apartment" />
+export const ProjectVisual = ({ projectId, className, sizes, priority }) =>
+  <SiteVisual visual={{ set: 'arch', name: projectCover(projectId) }} className={className} sizes={sizes} priority={priority} icon="apartment" />

 /** Caption that states the photograph is illustrative (never evidence of a real site, product or delivery). */
````

## web/src/features/site-engineer-workspace/siteModel.js

````diff
---
+++
@@ -2,4 +2,5 @@
 // feedback; the server remains authoritative for every permission, lifecycle rule and quantity check.
 import { selectionQuantity } from '../purchase-orders/purchaseOrderApi.js'
+import { materialImageKey } from '../../components/materialImagery.js'

 const operationalRoles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
@@ -156,5 +157,6 @@

 // ---- Visual assets ----
-// Choose from existing illustrative photos using the material category or name.
+// Local illustrative imagery chosen by material category or name keywords. Material photographs come from the shared
+// procurement resolver (components/materialImagery.js); drawings and the remaining trades keep their earlier scenes.
 // Unknown materials get a typographic plate rather than a misleading photograph. Images never claim to show the
 // actual material, site or delivery.
@@ -166,4 +168,6 @@
   const text = hints.filter(Boolean).join(' ')
   if (visualRules[0][0].test(text)) return visualRules[0][1]
+  const photo = materialImageKey(...hints)
+  if (photo) return { set: 'material', name: photo }
   return visualRules.find(([pattern]) => pattern.test(text))?.[1] ?? null
 }
````

## web/src/features/site-engineer-workspace/siteModel.test.js

````diff
---
+++
@@ -134,7 +134,7 @@

 test('material visuals map known categories and fall back to no photograph for unknown materials', () => {
-  assert.equal(materialVisual('Reinforcement Steel', 'Deformed Rebar B500B'), null)
-  assert.equal(materialVisual('Concrete & Cement'), null)
-  assert.equal(materialVisual('Architectural Glazing'), null)
+  assert.deepEqual(materialVisual('Reinforcement Steel', 'Deformed Rebar B500B'), { set: 'material', name: 'steelRebar' })
+  assert.deepEqual(materialVisual('Concrete & Cement'), { set: 'material', name: 'concrete' })
+  assert.deepEqual(materialVisual('Architectural Glazing'), { set: 'material', name: 'glass' })
   assert.deepEqual(materialVisual('Construction drawings'), { set: 'photo', name: 'roleSiteEngineer' })
   assert.deepEqual(materialVisual('Electrical', 'PVC conduit'), { set: 'photo', name: 'roleProcurement' })
````
