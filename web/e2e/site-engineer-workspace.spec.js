// Isolated, synthetic browser-contract tests for the Site Engineer architectural workspace. Every response is a local
// mock layered on the Project fixture; no live service, pilot record or credential is used.
import { test, expect } from '@playwright/test'
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

const P = fixtureId(1)
const me = fixtureId(50); const peer = fixtureId(60)
const id = {
  t1: fixtureId(301), t2: fixtureId(302), t3: fixtureId(303), t4: fixtureId(304), req1: fixtureId(311),
  m1: fixtureId(401), m2: fixtureId(402), m3: fixtureId(403), c1: fixtureId(411), c2: fixtureId(412), c3: fixtureId(413),
  r1: fixtureId(501), r2: fixtureId(502), r3: fixtureId(503), r4: fixtureId(504), r5: fixtureId(505),
  d1: fixtureId(701), d2: fixtureId(702), d3: fixtureId(703), i1: fixtureId(711), i2: fixtureId(712), poi1: fixtureId(721), poi2: fixtureId(722), po: fixtureId(731),
}
const hex = n => `${'0'.repeat(63)}${n % 10}`
const pageOf = (data, url) => {
  const number = Number(url?.searchParams.get('page') ?? 1); const size = Number(url?.searchParams.get('pageSize') ?? 25)
  return { data: data.slice((number - 1) * size, number * size), page: { number, size, totalItems: data.length, totalPages: data.length ? Math.ceil(data.length / size) : 0 } }
}
const shots = process.env.SITE_SHOTS
const viewports = { desktop: { width: 1440, height: 900 }, mobile: { width: 390, height: 844 } }

async function siteWorld(page, { roles = ['SITE_ENGINEER'] } = {}) {
  const state = await projectsFixture(page, { roles })
  state.members.get(P).push({ projectId: P, userId: me, fullName: 'Synthetic New User', buyerRoles: ['SITE_ENGINEER'], joinedAt: '2026-11-01T00:00:00Z', etag: fixtureTag('pm-v1', 600) })
  let revision = 10
  const tag = kind => fixtureTag(kind, revision++)
  const task = (taskId, title, status, owner, due) => ({ taskId, projectId: P, title, status, dueDate: due, assignedToUserId: owner, assigneeName: owner === me ? 'Synthetic New User' : 'Synthetic Peer',
    canManage: false, canOperate: owner === me && status !== 'COMPLETED', etag: tag('task-v1') })
  const material = (materialId, name, category, unit) => ({ materialId, name, defaultUnit: unit, materialCategoryName: category, materialCategoryId: fixtureId(400), specification: null })
  const item = (itemId, m, qty, spec = null) => ({ materialRequestItemId: itemId, materialId: m.materialId, materialName: m.name, requestedQuantity: qty, unit: m.defaultUnit, specification: spec })
  const materials = [material(id.m1, 'Synthetic rebar', 'Reinforcement Steel', 'ton'), material(id.m2, 'Synthetic cement', 'Concrete & Cement', 'bag'), material(id.m3, 'Synthetic acoustic panel', 'Specialist Fit-out', 'm2')]
  const request = (materialRequestId, owner, status, items, taskId = null) => ({ materialRequestId, projectId: P, requestedByUserId: owner, requestedByName: owner === me ? 'Synthetic New User' : 'Synthetic Peer',
    status, requiredDate: '2026-12-20', createdAt: '2026-12-01T08:00:00Z', taskId, items, etag: tag('mr-v1') })
  const w = state.world = {
    tasks: [task(id.t1, 'Synthetic slab pour', 'NOT_STARTED', me, '2026-01-05'), task(id.t2, 'Synthetic core wall', 'IN_PROGRESS', me, '2027-01-05'),
      task(id.t3, 'Synthetic peer survey', 'NOT_STARTED', peer, '2027-01-05'), task(id.t4, 'Synthetic finished footing', 'COMPLETED', me, '2026-10-01')],
    requirements: [{ taskMaterialRequirementId: id.req1, taskId: id.t1, materialId: id.m1, materialName: 'Synthetic rebar', unit: 'ton', requiredQuantity: '12.5', etag: tag('tmr-v1') }],
    requests: [request(id.r1, me, 'MODIFICATION_REQUESTED', [item(id.c1, materials[0], '10', 'Synthetic grade')], id.t1), request(id.r2, me, 'DRAFT', [item(id.c2, materials[1], '5')]),
      request(id.r3, peer, 'MODIFICATION_REQUESTED', [item(id.c3, materials[1], '7')]), request(id.r4, me, 'APPROVED', []), request(id.r5, me, 'PENDING_APPROVAL', [])],
    decisions: { [id.r1]: [{ materialRequestDecisionId: fixtureId(551), materialRequestId: id.r1, decidedByUserId: fixtureId(3), decision: 'MODIFICATION_REQUESTED', comments: 'Synthetic: reduce rebar to 8 ton.', decidedAt: '2026-12-08T11:15:00Z' }] },
    failNext: null, created: 0, deliveryEtag: `"delivery-v1.${hex(1)}"`, receipts: [],
  }
  const order = { purchaseOrderId: id.po, poNumber: 'PO-SYN-0891', rfqTitle: 'Synthetic rebar package', supplierName: 'Synthetic Metals Co' }
  const summary = (deliveryId, status, itemCount, confirmedCount) => ({ deliveryId, order, status, expectedDeliveryDate: '2026-12-09', dispatchedAt: status === 'PREPARING' ? null : '2026-12-08T08:00:00Z',
    deliveredAt: status === 'DELIVERED' ? '2026-12-09T09:00:00Z' : null, itemCount, confirmedCount })
  const lines = [
    { deliveryItemId: id.i1, purchaseOrderItemId: id.poi1, materialName: 'Synthetic rebar', unit: 'ton', specification: null, shippedQuantity: '10', receivedQuantity: null, acceptedQuantity: null, receivedByUserId: null, receiverName: null, receivedAt: null, discrepancies: [] },
    { deliveryItemId: id.i2, purchaseOrderItemId: id.poi2, materialName: 'Synthetic cement', unit: 'bag', specification: null, shippedQuantity: '5', receivedQuantity: null, acceptedQuantity: null, receivedByUserId: null, receiverName: null, receivedAt: null, discrepancies: [] }]
  const fulfillment = [
    { purchaseOrderItemId: id.poi1, materialName: 'Synthetic rebar', unit: 'ton', specification: null, orderedQuantity: '10', shippedQuantity: '10', receivedQuantity: '0', acceptedQuantity: '0', remainingQuantity: '10', availableToShip: '0' },
    { purchaseOrderItemId: id.poi2, materialName: 'Synthetic cement', unit: 'bag', specification: null, orderedQuantity: '5', shippedQuantity: '10', receivedQuantity: '5', acceptedQuantity: '5', remainingQuantity: '0', availableToShip: '0' }]
  const detail = () => ({ shipment: summary(id.d1, 'DELIVERED', 2, lines.filter(line => line.receivedAt).length), items: lines, fulfillment, canSetExpectedDate: false, canDispatch: false, canMarkDelivered: false, canReceive: true })
  const dto = ({ etag: _etag, ...value }) => value
  const mrSummary = ({ items, etag: _etag, ...value }) => ({ ...value, itemCount: items.length })
  const fail = (kind, error) => { if (w.failNext?.kind === kind) { const next = w.failNext; w.failNext = null; return error(next.status, next.code) } return null }

  state.before = async context => (await handle(context)) !== false
  async function handle({ route, url, method, body, json, error }) {
    const path = url.pathname.replace('/api/v1', '')
    const ifMatch = route.request().headers()['if-match']
    if (path === '/dashboard') return json({ role: 'SITE_ENGINEER', counts: { activeProjects: 1, completedProjects: 0, tasksNotStarted: 2, tasksInProgress: 1, tasksCompleted: 1, overdueTasks: 1,
      draftRequests: 1, pendingRequests: 1, returnedRequests: 1, approvedRequests: 1, rejectedRequests: 0, pendingReceivingLines: 2 }, preview: [{ id: id.d1, title: order.poNumber }] })
    if (path === `/projects/${P}/tasks`) return json({ ...pageOf(w.tasks.map(dto), url), canCreate: false })
    const taskMatch = path.match(/^\/tasks\/([0-9a-f-]{36})(\/start|\/complete|\/material-requirements)?$/)
    if (taskMatch) {
      const value = w.tasks.find(row => row.taskId === taskMatch[1]); if (!value) return error(404, 'RESOURCE_NOT_FOUND')
      if (taskMatch[2] === '/material-requirements') {
        if (method === 'POST') {
          if (w.requirements.some(row => row.taskId === value.taskId && row.materialId === body.materialId)) return error(409, 'TASK_MATERIAL_REQUIREMENT_EXISTS')
          const m = materials.find(entry => entry.materialId === body.materialId)
          const created = { taskMaterialRequirementId: fixtureId(380 + w.requirements.length), taskId: value.taskId, materialId: m.materialId, materialName: m.name, unit: m.defaultUnit, requiredQuantity: body.requiredQuantity, etag: tag('tmr-v1') }
          w.requirements.push(created); return json(created, 201, { ETag: created.etag })
        }
        return json(pageOf(w.requirements.filter(row => row.taskId === value.taskId), url))
      }
      if (method === 'POST') {
        if (ifMatch !== value.etag) return error(412, 'TASK_VERSION_CONFLICT')
        if (!value.canOperate) return error(403, 'ACCESS_DENIED')
        value.status = taskMatch[2] === '/start' ? 'IN_PROGRESS' : 'COMPLETED'; value.canOperate = value.status !== 'COMPLETED'; value.etag = tag('task-v1')
      }
      return json(dto(value), 200, { ETag: value.etag })
    }
    const reqMatch = path.match(/^\/task-material-requirements\/([0-9a-f-]{36})$/)
    if (reqMatch) { const value = w.requirements.find(row => row.taskMaterialRequirementId === reqMatch[1]); if (ifMatch !== value.etag) return error(412, 'TASK_VERSION_CONFLICT'); value.requiredQuantity = body.requiredQuantity; value.etag = tag('tmr-v1'); return json(value, 200, { ETag: value.etag }) }
    if (path === '/materials') { const search = (url.searchParams.get('search') ?? '').toLowerCase(); return json(pageOf(materials.filter(row => row.name.toLowerCase().includes(search)), url)) }
    if (path === `/projects/${P}/material-requests`) {
      if (method === 'POST') {
        if (state.projects[0].status === 'COMPLETED') return error(409, 'MATERIAL_REQUEST_INVALID_TRANSITION')
        const failed = fail('create', error); if (failed) return failed; w.created += 1
        const created = request(fixtureId(590 + w.created), me, 'DRAFT', [], body.taskId ?? null); created.requiredDate = body.requiredDate; w.requests.unshift(created); return json(dto(created), 201, { ETag: created.etag }) }
      const status = url.searchParams.get('status'); return json(pageOf(w.requests.filter(row => !status || row.status === status).map(mrSummary), url))
    }
    const mrMatch = path.match(/^\/material-requests\/([0-9a-f-]{36})(?:\/(items|submit|decisions))?$/)
    const itemMatch = path.match(/^\/material-request-items\/([0-9a-f-]{36})$/)
    if (mrMatch || itemMatch) {
      const value = mrMatch ? w.requests.find(row => row.materialRequestId === mrMatch[1]) : w.requests.find(row => row.items.some(line => line.materialRequestItemId === itemMatch[1]))
      if (!value) return error(404, 'RESOURCE_NOT_FOUND')
      if (mrMatch?.[2] === 'decisions') { if (value.requestedByUserId !== me) return error(404, 'RESOURCE_NOT_FOUND'); const rows = w.decisions[value.materialRequestId] ?? []; return json({ data: rows, page: { number: 1, size: 25, totalItems: rows.length, totalPages: rows.length ? 1 : 0 } }) }
      if (method === 'GET') return json(dto(value), 200, { ETag: value.etag })
      if (value.requestedByUserId !== me) return error(403, 'ACCESS_DENIED')
      if (ifMatch !== value.etag) return error(412, 'MATERIAL_REQUEST_VERSION_CONFLICT')
      if (state.projects[0].status === 'COMPLETED' || !['DRAFT', 'MODIFICATION_REQUESTED'].includes(value.status)) return error(409, 'MATERIAL_REQUEST_INVALID_TRANSITION')
      if (mrMatch?.[2] === 'items') { const failed = fail('add', error); if (failed) return failed
        if (value.items.some(line => line.materialId === body.materialId)) return error(409, 'MATERIAL_REQUEST_ITEM_EXISTS')
        value.items.push(item(fixtureId(560 + value.items.length + w.created * 5), materials.find(m => m.materialId === body.materialId), body.requestedQuantity, body.specification)) }
      else if (mrMatch?.[2] === 'submit') { if (!value.items.length) return error(422, 'MATERIAL_REQUEST_EMPTY'); value.status = 'PENDING_APPROVAL' }
      else if (itemMatch) { const index = value.items.findIndex(line => line.materialRequestItemId === itemMatch[1]); if (method === 'DELETE') value.items.splice(index, 1); else Object.assign(value.items[index], body) }
      else { if (Object.hasOwn(body, 'taskId') && value.status !== 'DRAFT') return error(409, 'MATERIAL_REQUEST_TASK_LOCKED'); Object.assign(value, body) }
      value.etag = tag('mr-v1'); return json(dto(value), 200, { ETag: value.etag })
    }
    if (path === '/deliveries') return json(pageOf([summary(id.d1, 'DELIVERED', 2, lines.filter(line => line.receivedAt).length), summary(id.d2, 'DELIVERED', 1, 1), summary(id.d3, 'DISPATCHED', 1, 0)], url))
    if (path === `/deliveries/${id.d1}`) return json(detail(), 200, { ETag: w.deliveryEtag })
    const receiveMatch = path.match(/^\/deliveries\/([0-9a-f-]{36})\/items\/([0-9a-f-]{36})\/receive$/)
    if (receiveMatch) {
      w.receipts.push({ body, ifMatch })
      const failed = fail('receive', error); if (failed) { w.deliveryEtag = `"delivery-v1.${hex(7)}"`; return failed }
      if (ifMatch !== w.deliveryEtag) return error(412, 'DELIVERY_VERSION_CONFLICT')
      const line = lines.find(entry => entry.deliveryItemId === receiveMatch[2]); if (line.receivedAt) return error(409, 'DELIVERY_ALREADY_RECEIVED')
      const shipped = Number(line.shippedQuantity); const received = Number(body.receivedQuantity)
      Object.assign(line, { receivedQuantity: body.receivedQuantity, acceptedQuantity: body.acceptedQuantity, receivedByUserId: me, receiverName: 'Synthetic New User', receivedAt: '2026-12-10T10:00:00Z',
        discrepancies: [...body.discrepancies, ...(received < shipped ? [{ type: 'SHORTAGE', affectedQuantity: String(shipped - received), description: null }] : []), ...(received > shipped ? [{ type: 'EXCESS', affectedQuantity: String(received - shipped), description: null }] : [])] })
      w.deliveryEtag = `"delivery-v1.${hex(3 + w.receipts.length)}"`
      return json(detail(), 200, { ETag: w.deliveryEtag })
    }
    return false
  }
  return state
}

const screens = [
  ['/dashboard', 'Welcome back, Synthetic New User'], [`/projects/${P}/tasks`, 'Site Tasks Workspace'], [`/tasks/${id.t1}`, 'Synthetic slab pour'],
  [`/projects/${P}/material-requests`, 'Material Requests Workspace'], [`/projects/${P}/material-requests/new`, 'Material Request Builder'],
  [`/material-requests/${id.r1}`, 'Synthetic Harbor Project'], ['/deliveries', 'Site Receiving Workspace'], [`/deliveries/${id.d1}`, 'Material Receiving & Inspection'],
]
const writes = state => state.calls.filter(call => call.method !== 'GET' && !call.path.endsWith('/csrf'))

for (const [size, viewport] of Object.entries(viewports)) {
  for (const language of ['en', 'ar']) {
    test(`Site Engineer reaches all eight screens in ${language} at ${size}`, async ({ page }) => {
      test.setTimeout(90_000)
      const errors = []; page.on('pageerror', error => errors.push(error.message))
      await page.setViewportSize(viewport)
      await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
      const state = await siteWorld(page)
      for (const [path, heading] of screens) {
        await page.goto(path)
        await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
        const h1 = page.getByRole('heading', { level: 1 }); await expect(h1).toHaveCount(1)
        if (language === 'en' || /Synthetic/.test(heading)) await expect(h1).toContainText(language === 'ar' && heading.startsWith('Welcome') ? 'Synthetic New User' : heading)
        await expect(page.locator('main [role="alert"]')).toHaveCount(0)
        await expect(page.getByRole('status').filter({ hasText: /Loading|جارٍ تحميل/ })).toHaveCount(0)
        expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(0)
        if (shots) await page.screenshot({ path: `${shots}/${size}-${language}${path.replace(/[/]/g, '_')}.png`, fullPage: true, animations: 'disabled' })
      }
      expect(errors).toEqual([]); expect(writes(state)).toHaveLength(0)
    })
  }
}

test('empty and error states render safely and are captured', async ({ page }) => {
  const state = await siteWorld(page)
  state.world.requests = []
  await page.goto(`/projects/${P}/material-requests`)
  await expect(page.getByText('Nothing is waiting for your changes.')).toBeVisible()
  if (shots) await page.screenshot({ path: `${shots}/state-empty-requests.png`, fullPage: true, animations: 'disabled' })
  const original = state.before
  state.before = async context => context.url.pathname === '/api/v1/deliveries' ? (await context.error(503, 'DELIVERY_UNAVAILABLE'), true) : original(context)
  await page.goto('/deliveries')
  await expect(page.getByRole('alert')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible()
  if (shots) await page.screenshot({ path: `${shots}/state-error-receiving.png`, fullPage: true, animations: 'disabled' })
})

test('task ownership: only my unfinished tasks are actionable; peer and completed tasks stay read-only', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto(`/projects/${P}/tasks`)
  const focus = page.getByRole('region', { name: 'Immediate Execution Focus' })
  await expect(focus.getByRole('link')).toHaveCount(2)
  await expect(focus).not.toContainText('Synthetic peer survey')
  await page.getByRole('group', { name: 'Task scope' }).getByRole('button', { name: /All loaded/ }).click()
  await expect(page.getByRole('region', { name: 'Not started' })).toContainText('Synthetic peer survey')
  await page.goto(`/tasks/${id.t3}`)
  await expect(page.getByText('Only the assigned Site Engineer can operate this Task.', { exact: false })).toBeVisible()
  await expect(page.getByRole('button', { name: /Start Task|Add Material Requirement|Edit Quantity/ })).toHaveCount(0)
  await page.goto(`/tasks/${id.t4}`)
  await expect(page.getByText('Completed tasks are immutable.')).toBeVisible()
  await expect(page.getByRole('button', { name: /Complete Task|Add Material Requirement|Edit Quantity/ })).toHaveCount(0)
  expect(writes(state)).toHaveLength(0)
})

test('execution studio starts my task, adds a requirement without duplicates and rejects unsupported precision', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto(`/tasks/${id.t1}`)
  await page.getByRole('button', { name: 'Start Task' }).click()
  await page.getByRole('dialog', { name: 'Start Task' }).getByRole('button', { name: 'Start', exact: true }).click()
  await expect(page.getByText('Task started.')).toBeVisible()
  await page.getByRole('button', { name: 'Change quantity of Synthetic rebar' }).click()
  const dialog = page.getByRole('dialog', { name: 'Change Required Quantity' })
  await dialog.getByLabel(/New required quantity/).fill('1.2345')
  await dialog.getByRole('button', { name: 'Save Quantity' }).click()
  await expect(dialog.getByRole('alert')).toBeVisible()
  await dialog.getByLabel(/New required quantity/).fill('14.25')
  await dialog.getByRole('button', { name: 'Save Quantity' }).click()
  await expect(page.locator('.sw-qty').first()).toContainText('14.25')
  await page.getByRole('button', { name: 'Add Material Requirement' }).click()
  const picker = page.getByRole('dialog', { name: 'Add Catalog Material' })
  await expect(picker.getByRole('button', { name: /Synthetic rebar/ })).toBeDisabled()
  await picker.getByRole('button', { name: /Synthetic cement/ }).click()
  await picker.getByLabel(/Required quantity/).fill('30')
  await picker.getByRole('button', { name: 'Add Requirement' }).click()
  await expect(page.getByRole('list', { name: 'Material requirements' }).locator(':scope > li')).toHaveCount(2)
  const calls = writes(state).map(call => `${call.method} ${call.path.split('/').slice(-1)[0]}`)
  expect(calls).toEqual(['POST start', `PATCH ${id.req1}`, 'POST material-requirements'])
  expect(writes(state).slice(0, 2).every(call => call.ifMatch)).toBe(true)
  expect(state.calls.some(call => call.method === 'POST' && call.path.includes('/material-requests'))).toBe(false)
})

test('builder saves a new draft step by step, keeps unsaved lines on a partial failure, then submits', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto(`/projects/${P}/material-requests/new/${id.t1}`)
  await expect(page.getByLabel('Linked Task (optional)')).toHaveValue(id.t1)
  await page.getByRole('button', { name: 'Add Synthetic rebar' }).click()
  await page.getByRole('button', { name: 'Add Synthetic cement' }).click()
  await expect(page.getByRole('button', { name: 'Synthetic rebar is already in the request' })).toBeDisabled()
  await page.getByLabel('Quantity (ton)').fill('2.5000')
  await page.getByLabel('Quantity (bag)').fill('40')
  await page.getByRole('button', { name: 'Save Draft' }).click()
  await expect(page.getByRole('alert').first()).toBeVisible()
  expect(writes(state)).toHaveLength(0)
  await page.getByLabel('Quantity (ton)').fill('2.5')
  state.world.failNext = { kind: 'add', status: 503, code: 'MATERIAL_REQUEST_UNAVAILABLE' }
  await page.getByRole('button', { name: 'Save Draft' }).click()
  await expect(page.getByText(/Changes saved before the failure are kept/)).toBeVisible()
  await expect(page.getByText('Draft saved', { exact: true })).toHaveCount(0)
  await expect(page.getByText('New line · not saved yet')).toHaveCount(2)
  await page.getByRole('button', { name: 'Save Draft' }).click()
  await expect(page.getByText('Draft saved.')).toBeVisible()
  await expect(page.getByText('Saved line')).toHaveCount(2)
  await page.getByRole('button', { name: 'Submit for Approval' }).click()
  await page.getByRole('dialog', { name: 'Submit for Approval' }).getByRole('button', { name: 'Submit', exact: true }).click()
  await expect(page.getByText('Submitted for approval. The request is frozen until a Manager decides.')).toBeVisible()
  const kinds = writes(state).map(call => `${call.method} ${call.path.split('/').slice(-1)[0]}`)
  expect(kinds).toEqual(['POST material-requests', 'POST items', 'POST items', 'POST items', 'POST submit'])
  expect(writes(state).filter(call => call.path.endsWith('/submit'))[0].ifMatch).toMatch(/^"mr-v1\./)
})

const completedProjectNotice = 'This Project is completed. New requests and edits are unavailable.'

test('BP-04 Builder completion before save preserves draft fields and sends no write', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto(`/projects/${P}/material-requests/new/${id.t1}`)
  await page.getByRole('button', { name: 'Add Synthetic rebar' }).click()
  const quantity = page.getByLabel('Quantity (ton)')
  await quantity.fill('8')
  state.projects[0].status = 'COMPLETED'

  await page.getByRole('button', { name: 'Save Draft' }).click()

  await expect(page.getByText(completedProjectNotice)).toBeVisible()
  await expect(quantity).toHaveValue('8')
  await expect(quantity).toBeDisabled()
  await expect(page.getByLabel('Linked Task (optional)')).toHaveValue(id.t1)
  await expect(page.getByRole('button', { name: 'Save Draft' })).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Submit for Approval' })).toBeDisabled()
  expect(writes(state)).toHaveLength(0)
})

async function editSavedDraft(page) {
  const state = await siteWorld(page)
  const saved = structuredClone(state.world.requests.find(request => request.materialRequestId === id.r2))
  await page.goto(`/material-requests/${id.r2}/edit`)
  const quantity = page.getByLabel('Quantity (bag)')
  await expect(quantity).toHaveValue('5')
  await quantity.fill('8')
  return { state, saved, quantity }
}

async function expectFrozenDraft(page, { state, saved, quantity }) {
  await expect(page.getByText(completedProjectNotice)).toBeVisible()
  await expect(quantity).toHaveValue('8')
  await expect(quantity).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Remove Synthetic cement' })).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Save Draft' })).toBeDisabled()
  await expect(page.getByRole('button', { name: 'Submit for Approval' })).toBeDisabled()
  expect(state.world.requests.find(request => request.materialRequestId === id.r2)).toEqual(saved)
}

test('BP-04 Builder rechecks Project completion before saving an existing draft', async ({ page }) => {
  const editor = await editSavedDraft(page)
  const { state } = editor
  state.projects[0].status = 'COMPLETED'
  const start = state.calls.length
  await page.getByRole('button', { name: 'Save Draft' }).click()

  await expectFrozenDraft(page, editor)
  expect(state.calls.slice(start)).toContainEqual(expect.objectContaining({ method: 'GET', path: `/api/v1/projects/${P}` }))
  expect(writes(state)).toHaveLength(0)
})

test('BP-04 Builder keeps saved draft edits when the Project completes between preflight and PATCH', async ({ page }) => {
  const editor = await editSavedDraft(page)
  const { state, saved } = editor
  const path = `/api/v1/material-request-items/${id.c2}`
  await page.route(`**${path}`, async route => {
    if (route.request().method() === 'PATCH') state.projects[0].status = 'COMPLETED'
    await route.fallback()
  })
  const start = state.calls.length
  const rejection = page.waitForResponse(response => new URL(response.url()).pathname === path && response.request().method() === 'PATCH')
  await page.getByRole('button', { name: 'Save Draft' }).click()

  const response = await rejection
  expect(response.status()).toBe(409)
  expect((await response.json()).code).toBe('MATERIAL_REQUEST_INVALID_TRANSITION')
  await expectFrozenDraft(page, editor)
  const calls = state.calls.slice(start)
  const preflight = calls.findIndex(call => call.method === 'GET' && call.path === `/api/v1/projects/${P}`)
  expect(preflight).toBeGreaterThanOrEqual(0)
  expect(preflight).toBeLessThan(calls.findIndex(call => call.method === 'PATCH'))
  expect(writes(state)).toEqual([expect.objectContaining({
    method: 'PATCH', path, ifMatch: saved.etag, body: expect.objectContaining({ requestedQuantity: '8' }),
  })])
})

test('BP-04 Builder requires a new confirmed submit after Project status is unavailable', async ({ page }) => {
  const state = await siteWorld(page)
  const initialTag = state.world.requests.find(request => request.materialRequestId === id.r2).etag
  await page.goto(`/material-requests/${id.r2}/edit`)
  const quantity = page.getByLabel('Quantity (bag)')
  await quantity.fill('8')
  const openSubmit = page.getByRole('button', { name: 'Submit for Approval' })
  const confirm = page.getByRole('dialog').getByRole('button', { name: 'Submit', exact: true })
  await openSubmit.click()
  state.next = { method: 'GET', path: `/api/v1/projects/${P}`, status: 503, code: 'PROJECT_UNAVAILABLE' }
  await confirm.click()

  await expect(page.getByText(/Project access is temporarily unavailable/)).toBeVisible()
  await expect(quantity).toHaveValue('8')
  await expect(openSubmit).toBeDisabled()
  expect(writes(state)).toHaveLength(0)
  await page.getByRole('alert').getByRole('button', { name: 'Try again' }).click()
  await expect(openSubmit).toBeEnabled()
  expect(writes(state)).toHaveLength(0)

  await openSubmit.click()
  await confirm.click()
  await expect(page.getByText('Submitted for approval.', { exact: false })).toBeVisible()
  const [save, submit] = writes(state)
  expect(writes(state)).toHaveLength(2)
  expect(save.ifMatch).toBe(initialTag)
  expect(submit.ifMatch).toMatch(/^"mr-v1\./)
  expect(submit.ifMatch).not.toBe(initialTag)
})

test('BP-04 Builder stops an in-flight save when the server rejects a later step', async ({ page }) => {
  const state = await siteWorld(page)
  await page.route('**/api/v1/material-requests/*/items', async route => {
    if (route.request().method() === 'POST') state.projects[0].status = 'COMPLETED'
    await route.fallback()
  })
  await page.goto(`/projects/${P}/material-requests/new`)
  await page.getByRole('button', { name: 'Add Synthetic rebar' }).click()
  await page.getByRole('button', { name: 'Add Synthetic cement' }).click()
  await page.getByLabel('Quantity (ton)').fill('8')
  await page.getByLabel('Quantity (bag)').fill('40')
  await page.getByRole('button', { name: 'Save Draft' }).click()

  await expect(page.getByText(completedProjectNotice)).toBeVisible()
  await expect(page.getByLabel('Quantity (ton)')).toHaveValue('8')
  await expect(page.getByLabel('Quantity (bag)')).toHaveValue('40')
  await expect(page.getByRole('button', { name: 'Save Draft' })).toBeDisabled()
  expect(writes(state).map(call => call.path.split('/').at(-1))).toEqual(['material-requests', 'items'])
  expect(state.world.requests[0]).toMatchObject({ status: 'DRAFT', items: [] })
})

test('a returned request shows Manager feedback and resubmits with its task locked; peer and pending requests stay read-only', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto(`/projects/${P}/material-requests`)
  await expect(page.getByRole('region', { name: 'Requires Your Attention' }).locator(':scope li')).toHaveCount(1)
  await page.getByRole('group', { name: 'Filter submitted and decided requests' }).getByRole('button', { name: /Peer returned/ }).click()
  await expect(page.getByRole('table')).toContainText('Synthetic Peer')
  await page.goto(`/material-requests/${id.r1}`)
  await expect(page.getByRole('region', { name: 'Manager Modification Feedback' })).toContainText('Synthetic: reduce rebar to 8 ton.')
  await page.getByRole('banner').getByRole('link', { name: 'Edit & Resubmit Request' }).click()
  await expect(page.getByLabel('Linked Task (locked after first submission)')).toBeDisabled()
  await page.getByLabel('Quantity (ton)').fill('8')
  await page.getByRole('button', { name: 'Resubmit for Approval' }).click()
  await page.getByRole('dialog', { name: 'Resubmit for Approval' }).getByRole('button', { name: 'Submit', exact: true }).click()
  await expect(page.getByText('Submitted for approval.', { exact: false })).toBeVisible()
  expect(writes(state).map(call => `${call.method} ${call.path.split('/').slice(-2).join('/')}`)).toEqual([`PATCH material-request-items/${id.c1}`, `POST ${id.r1}/submit`])
  await page.goto(`/material-requests/${id.r5}`)
  await expect(page.getByRole('link', { name: /Edit|Request Builder/ })).toHaveCount(0)
  await page.goto(`/material-requests/${id.r3}/edit`)
  await expect(page.getByText('This request is read-only for you.', { exact: false })).toBeVisible()
  await expect(page.getByRole('button', { name: /Save Draft|Submit/ })).toHaveCount(0)
})

test('receiving respects zero remaining demand, recovers from a stale version and shows the immutable server receipt', async ({ page }) => {
  const state = await siteWorld(page)
  await page.goto('/deliveries')
  await expect(page.getByRole('region', { name: 'Delivered — Receipt Pending' })).toContainText('PO-SYN-0891')
  await expect(page.getByRole('region', { name: 'Upcoming Shipments (Not Yet Delivered)' })).toContainText('Dispatched')
  await page.getByRole('link', { name: 'Inspect and receive PO-SYN-0891' }).click()
  await page.getByRole('button', { name: /Synthetic cement/ }).click()
  await expect(page.locator('.aw-qty-grid').first()).toContainText('0')
  await page.getByLabel('Physically received (bag)').fill('5')
  await page.getByLabel('Accepted (bag)').fill('5')
  await expect(page.getByText('Accepted quantity cannot exceed the remaining order quantity.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Review & Confirm Receipt' })).toBeDisabled()
  await page.getByLabel('Accepted (bag)').fill('0')
  await page.getByRole('button', { name: 'Rejected' }).click()
  await page.getByLabel('Affected quantity').fill('5')
  await expect(page.getByRole('button', { name: 'Review & Confirm Receipt' })).toBeEnabled()
  state.world.failNext = { kind: 'receive', status: 412, code: 'DELIVERY_VERSION_CONFLICT' }
  await page.getByRole('button', { name: 'Review & Confirm Receipt' }).click()
  await page.getByRole('dialog', { name: 'Confirm physical receipt' }).getByRole('button', { name: 'Confirm Receipt' }).click()
  await expect(page.getByText(/The shipment changed before your confirmation/)).toBeVisible()
  await expect(page.getByLabel('Accepted (bag)')).toHaveValue('0')
  await page.getByRole('button', { name: 'Review & Confirm Receipt' }).click()
  await page.getByRole('dialog', { name: 'Confirm physical receipt' }).getByRole('button', { name: 'Confirm Receipt' }).click()
  await expect(page.getByText('Receipt confirmed (read-only)')).toBeVisible()
  await expect(page.getByText('Confirmed by Synthetic New User')).toBeVisible()
  await expect(page.getByLabel('Accepted (bag)')).toHaveCount(0)
  const [first, second] = state.world.receipts
  expect(first.body).toEqual({ receivedQuantity: '5', acceptedQuantity: '0', discrepancies: [{ type: 'REJECTED', affectedQuantity: '5', description: null }] })
  expect(second.ifMatch).toBe(`"delivery-v1.${hex(7)}"`)
})

test('reconciliation requires discrepancies for the unaccepted portion and derives shortage automatically', async ({ page }) => {
  await siteWorld(page)
  await page.goto(`/deliveries/${id.d1}`)
  await page.getByLabel('Physically received (ton)').fill('8')
  await page.getByLabel('Accepted (ton)').fill('7')
  await expect(page.getByText('Discrepancy quantities must explain exactly the unaccepted quantity.')).toBeVisible()
  await expect(page.locator('.sw-review')).toContainText('Automatic shortage')
  await page.getByRole('button', { name: 'Damaged' }).click()
  await page.getByLabel('Affected quantity').fill('1')
  await expect(page.getByRole('button', { name: 'Review & Confirm Receipt' })).toBeEnabled()
})

test('missing images fall back to a typographic plate without breaking the layout', async ({ page }) => {
  await siteWorld(page)
  await page.route('**/images/**', route => route.abort())
  await page.goto(`/projects/${P}/material-requests/new`)
  await expect(page.getByRole('list', { name: 'Catalog materials' }).locator('.sw-plate')).toHaveCount(3)
  expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(0)
})

test('mixed-role sessions keep the shared screens', async ({ page }) => {
  await siteWorld(page, { roles: ['SITE_ENGINEER', 'PROCUREMENT_OFFICER'] })
  await page.goto(`/projects/${P}/tasks`)
  await expect(page.getByRole('heading', { level: 1, name: 'Tasks' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Site Tasks Workspace' })).toHaveCount(0)
})
