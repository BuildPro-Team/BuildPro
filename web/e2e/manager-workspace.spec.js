// Isolated, synthetic browser-contract tests for the Manager Architectural & Signature workspaces.
// Every response is a local mock layered on the Project fixture; no live service, record or credential is used.
import { test, expect } from '@playwright/test'
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

const P = fixtureId(1)
const id = {
  task1: fixtureId(301), task2: fixtureId(302), task3: fixtureId(303), req1: fixtureId(311),
  mr1: fixtureId(401), mr2: fixtureId(402), mrItem: fixtureId(403), material: fixtureId(404), category: fixtureId(405),
  rfq: fixtureId(501), rfqItem1: fixtureId(502), rfqItem2: fixtureId(503), quoteFull: fixtureId(511), quotePartial: fixtureId(512), supplier: fixtureId(520),
  po: fixtureId(601), poItem: fixtureId(602), delivery: fixtureId(701), deliveryItem: fixtureId(702),
  conversation: fixtureId(801), message1: fixtureId(802), note1: fixtureId(901), note2: fixtureId(902),
  engineer: fixtureId(10), otherManager: fixtureId(77), supplierA: fixtureId(940), supplierB: fixtureId(941),
}
const hex = n => `${'0'.repeat(63)}${n % 10}`
const pageOf = (data, number = 1, size = 25) => ({ data, page: { number, size, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const shots = process.env.MANAGER_SHOTS
const viewports = { desktop: { width: 1440, height: 900 }, tablet: { width: 768, height: 1024 }, mobile: { width: 390, height: 844 } }

async function managerWorld(page) {
  const state = await projectsFixture(page, { roles: ['MANAGER'] })
  const member = { projectId: P, userId: id.engineer, fullName: 'Synthetic Person 01', buyerRoles: ['SITE_ENGINEER'], joinedAt: '2026-11-01T00:00:00Z', etag: fixtureTag('pm-v1', 500) }
  state.members.get(P).push(member)
  let revision = 10
  const task = (taskId, title, status, assigned) => ({ taskId, projectId: P, title, status, dueDate: status === 'COMPLETED' ? '2026-11-01' : '2026-01-02',
    assignedToUserId: assigned ? id.engineer : null, assigneeName: assigned ? 'Synthetic Person 01' : null, canManage: status !== 'COMPLETED', canOperate: status !== 'COMPLETED', etag: fixtureTag('task-v1', revision++) })
  const w = state.world = {
    tasks: [task(id.task1, 'Synthetic slab pour', 'NOT_STARTED', true), task(id.task2, 'Synthetic facade check', 'IN_PROGRESS', true), task(id.task3, 'Synthetic unassigned survey', 'NOT_STARTED', false)],
    requirements: [{ taskMaterialRequirementId: id.req1, taskId: id.task1, materialId: id.material, materialName: 'Synthetic cement', unit: 'bag', requiredQuantity: '40', etag: fixtureTag('tmr-v1', 1) }],
    requests: [
      { materialRequestId: id.mr1, projectId: P, requestedByUserId: id.engineer, requestedByName: 'Synthetic Person 01', status: 'PENDING_APPROVAL', requiredDate: '2026-12-20', createdAt: '2026-12-01T08:00:00Z', taskId: id.task1,
        items: [{ materialRequestItemId: id.mrItem, materialId: id.material, materialName: 'Synthetic cement', requestedQuantity: '40', unit: 'bag', specification: 'Synthetic grade' }], etag: fixtureTag('mr-v1', 1) },
      { materialRequestId: id.mr2, projectId: P, requestedByUserId: fixtureId(3), requestedByName: 'Synthetic Manager', status: 'PENDING_APPROVAL', requiredDate: null, createdAt: '2026-12-02T08:00:00Z', taskId: null,
        items: [], etag: fixtureTag('mr-v1', 2) },
    ],
    decisions: [], decisionNext: null,
    notifications: [
      { notificationId: id.note1, notificationType: 'QuotationSubmitted', content: 'A supplier submitted a quotation.', isRead: false, createdAt: new Date().toISOString() },
      { notificationId: id.note2, notificationType: 'PurchaseOrderIssued', content: 'A purchase order was issued to your organization.', isRead: true, createdAt: '2026-10-01T10:00:00Z' },
    ],
    messages: [{ messageId: id.message1, senderUserId: id.engineer, senderName: 'Synthetic Person 01', content: 'Synthetic opening note', sentAt: '2026-12-08T09:00:00Z' }],
    sendFailures: 0, sends: [], created: [],
  }
  const rfq = { rfqId: id.rfq, projectId: P, title: 'Synthetic steel package', currencyCode: 'USD', status: 'ISSUED', submissionDeadline: '2027-12-01T00:00:00Z', createdAt: '2026-11-20T00:00:00Z',
    items: [{ rfqItemId: id.rfqItem1, materialId: id.material, materialName: 'Synthetic rebar', requestedQuantity: '150', unit: 'ton', requiredDeliveryDate: '2026-12-30', specification: null },
      { rfqItemId: id.rfqItem2, materialId: id.category, materialName: 'Synthetic beam', requestedQuantity: '85', unit: 'ton', requiredDeliveryDate: null, specification: 'S355' }],
    sources: [{ rfqItemId: id.rfqItem1, materialRequestId: id.mr1, materialRequestItemId: id.mrItem, allocatedQuantity: '150' }],
    suppliers: [{ supplierId: id.supplier, companyName: 'Synthetic Steel Co', invitedAt: '2026-11-21T00:00:00Z', status: 'INVITED' }], canEdit: false, canIssue: false, canCancel: false }
  const line = (quotationItemId, rfqItemId, materialName, offeredQuantity, unitPrice, days) => ({ quotationItemId, rfqItemId, materialName, unit: 'ton', offeredQuantity, unitPrice, estimatedDeliveryDays: days })
  const offers = [
    { quotationId: id.quoteFull, supplierName: 'Synthetic Steel Co', paymentTerms: 'Net 30', items: [line(fixtureId(531), id.rfqItem1, 'Synthetic rebar', '150', '740.00', 7), line(fixtureId(532), id.rfqItem2, 'Synthetic beam', '85', '1180.00', 12)] },
    { quotationId: id.quotePartial, supplierName: 'Synthetic Partial Metals', paymentTerms: null, items: [line(fixtureId(533), id.rfqItem1, 'Synthetic rebar', '80', '725.00', null)] },
  ]
  const order = { purchaseOrderId: id.po, poNumber: 'PO-SYN-0001', rfqTitle: rfq.title, supplierName: 'Synthetic Steel Co', currencyCode: 'USD', status: 'ISSUED', orderedAt: '2026-12-02T10:00:00Z' }
  const fulfillment = [{ purchaseOrderItemId: id.poItem, materialName: 'Synthetic rebar', unit: 'ton', specification: null, orderedQuantity: '150', shippedQuantity: '80', receivedQuantity: '78', acceptedQuantity: '78', remainingQuantity: '72', availableToShip: '70' }]
  const shipment = { deliveryId: id.delivery, order: { purchaseOrderId: id.po, poNumber: order.poNumber, rfqTitle: rfq.title, supplierName: order.supplierName }, status: 'DELIVERED', expectedDeliveryDate: '2026-12-08', dispatchedAt: '2026-12-07T08:00:00Z', deliveredAt: '2026-12-08T14:00:00Z', itemCount: 1, confirmedCount: 1 }
  const conversation = { conversationId: id.conversation, context: { contextType: 'PO', resourceId: id.po, title: 'PO-SYN-0001 · Synthetic Steel Co' }, createdAt: '2026-12-07T09:00:00Z',
    participants: [{ userId: fixtureId(3), fullName: 'Synthetic Manager' }, { userId: id.engineer, fullName: 'Synthetic Person 01' }] }
  const dto = ({ etag: _etag, ...value }) => value
  const summary = ({ items, etag: _etag, ...value }) => ({ ...value, itemCount: items.length })

  // The Project fixture skips its own routing only when `before` resolves truthy.
  state.before = async context => (await handle(context)) !== false
  async function handle({ route, url, method, body, json, error }) {
    const path = url.pathname.replace('/api/v1', '')
    const tagged = (value, etag) => json(dto(value), 200, { ETag: etag })
    // Tasks
    if (path === `/projects/${P}/tasks`) {
      if (method === 'POST') { const created = { ...task(fixtureId(390 + w.tasks.length), body.title, 'NOT_STARTED', Boolean(body.assignedToUserId)), dueDate: body.dueDate }; w.tasks.unshift(created); return json(dto(created), 201, { ETag: created.etag }) }
      return json({ ...pageOf(w.tasks.filter(row => !url.searchParams.get('status') || row.status === url.searchParams.get('status')).map(dto)), canCreate: true })
    }
    const taskMatch = path.match(/^\/tasks\/([0-9a-f-]{36})(\/start|\/complete|\/material-requirements)?$/)
    if (taskMatch) {
      const value = w.tasks.find(row => row.taskId === taskMatch[1]); if (!value) return error(404, 'RESOURCE_NOT_FOUND')
      if (taskMatch[2] === '/material-requirements') {
        if (method === 'POST') { const created = { taskMaterialRequirementId: fixtureId(380 + w.requirements.length), taskId: value.taskId, materialId: body.materialId, materialName: 'Synthetic cement', unit: 'bag', requiredQuantity: body.requiredQuantity, etag: fixtureTag('tmr-v1', revision++) }; w.requirements.push(created); return json(created, 201, { ETag: created.etag }) }
        return json(pageOf(w.requirements.filter(row => row.taskId === value.taskId)))
      }
      if (method !== 'GET' && route.request().headers()['if-match'] !== value.etag) return error(412, 'TASK_VERSION_CONFLICT')
      if (taskMatch[2]) value.status = taskMatch[2] === '/start' ? 'IN_PROGRESS' : 'COMPLETED'
      if (method === 'PATCH') Object.assign(value, { title: body.title, dueDate: body.dueDate }, Object.hasOwn(body, 'assignedToUserId') ? { assignedToUserId: body.assignedToUserId, assigneeName: body.assignedToUserId ? 'Synthetic Person 01' : null } : {})
      if (method !== 'GET') value.etag = fixtureTag('task-v1', revision++)
      return tagged(value, value.etag)
    }
    if (path === '/materials') return json(pageOf([{ materialId: id.material, materialCategoryId: id.category, materialCategoryName: 'Structural', name: 'Synthetic cement', defaultUnit: 'bag', specification: 'Synthetic specification text' }]))
    if (path === '/material-categories') return json(pageOf([{ materialCategoryId: id.category, name: 'Structural' }]))
    // Material Requests and decisions
    if (path === `/projects/${P}/material-requests`) {
      const status = url.searchParams.get('status'); const rows = w.requests.filter(row => !status || row.status === status)
      const size = Number(url.searchParams.get('pageSize') ?? 25)
      return json({ data: rows.slice(0, size).map(summary), page: { number: 1, size, totalItems: rows.length, totalPages: rows.length ? Math.ceil(rows.length / size) : 0 } })
    }
    const mrMatch = path.match(/^\/material-requests\/([0-9a-f-]{36})(?:\/(approve|reject|request-modification|decisions))?$/)
    if (mrMatch) {
      const value = w.requests.find(row => row.materialRequestId === mrMatch[1]); if (!value) return error(404, 'RESOURCE_NOT_FOUND')
      if (mrMatch[2] === 'decisions') { const rows = w.decisions.filter(row => row.materialRequestId === value.materialRequestId); return json({ data: rows, page: { number: 1, size: 25, totalItems: rows.length, totalPages: rows.length ? 1 : 0 } }) }
      if (mrMatch[2]) {
        if (w.decisionNext) { const next = w.decisionNext; w.decisionNext = null; next.change?.(value); return error(next.status, next.code) }
        if (route.request().headers()['if-match'] !== value.etag) return error(412, 'MATERIAL_REQUEST_VERSION_CONFLICT')
        if (mrMatch[2] !== 'approve' && !body.comments?.trim()) return error(422, 'MATERIAL_REQUEST_VALIDATION_FAILED')
        value.status = { approve: 'APPROVED', reject: 'REJECTED', 'request-modification': 'MODIFICATION_REQUESTED' }[mrMatch[2]]
        value.etag = fixtureTag('mr-v1', revision++)
        w.decisions.unshift({ materialRequestDecisionId: fixtureId(450 + w.decisions.length), materialRequestId: value.materialRequestId, decidedByUserId: fixtureId(3), decision: value.status, comments: body.comments, decidedAt: '2026-12-09T10:00:00Z' })
      }
      return tagged(value, value.etag)
    }
    // Commercial
    if (path === `/projects/${P}/rfqs`) return json({ ...pageOf([{ rfqId: rfq.rfqId, title: rfq.title, currencyCode: rfq.currencyCode, status: rfq.status, submissionDeadline: rfq.submissionDeadline }]), canCreate: false })
    if (path === `/rfqs/${id.rfq}`) return json(rfq, 200, { ETag: `"rfq-v1.${hex(1)}"` })
    if (path === `/rfqs/${id.rfq}/quotations`) return json({ rfqId: id.rfq, title: rfq.title, rfqStatus: 'ISSUED', currencyCode: 'USD', ...pageOf(offers.map(offer => ({ quotationId: offer.quotationId, supplierName: offer.supplierName, submittedAt: '2026-12-01T12:00:00Z', itemCount: offer.items.length }))) })
    if (path === `/rfqs/${id.rfq}/quotation-comparison`) return json({ rfqId: id.rfq, title: rfq.title, rfqStatus: 'ISSUED', currencyCode: 'USD', submissionDeadline: rfq.submissionDeadline, canIssue: false,
      demand: rfq.items.map(item => ({ rfqItemId: item.rfqItemId, materialName: item.materialName, unit: item.unit, requestedQuantity: item.requestedQuantity, remainingQuantity: item.requestedQuantity, requiredDeliveryDate: item.requiredDeliveryDate, specification: item.specification })), offers },
    200, { ETag: `"po-selection-v1.${hex(2)}"` })
    const quoteMatch = path.match(/^\/quotations\/([0-9a-f-]{36})$/)
    if (quoteMatch) { const offer = offers.find(entry => entry.quotationId === quoteMatch[1]); return offer ? json({ quotationId: offer.quotationId, rfqId: id.rfq, title: rfq.title, rfqStatus: 'ISSUED', supplierName: offer.supplierName, currencyCode: 'USD', paymentTerms: offer.paymentTerms, submittedAt: '2026-12-01T12:00:00Z', items: offer.items }) : error(404, 'RESOURCE_NOT_FOUND') }
    if (path === '/purchase-orders') return json(pageOf([order]))
    if (path === `/purchase-orders/${id.po}`) return json({ order, items: [{ purchaseOrderItemId: id.poItem, materialName: 'Synthetic rebar', unit: 'ton', orderedQuantity: '150', unitPrice: '740.00', lineTotal: '111000.00', estimatedDeliveryDays: 7, specification: null }], total: '111000.00', paymentTerms: 'Net 30' })
    if (path === `/purchase-orders/${id.po}/deliveries`) return json({ order: shipment.order, lines: fulfillment, shipments: [shipment], canCreate: false }, 200, { ETag: `"delivery-v1.${hex(3)}"` })
    if (path === '/deliveries') return json(pageOf([shipment]))
    if (path === `/deliveries/${id.delivery}`) return json({ shipment, fulfillment, canSetExpectedDate: false, canDispatch: false, canMarkDelivered: false, canReceive: false,
      items: [{ deliveryItemId: id.deliveryItem, purchaseOrderItemId: id.poItem, materialName: 'Synthetic rebar', unit: 'ton', specification: null, shippedQuantity: '80', receivedQuantity: '78', acceptedQuantity: '78', receivedByUserId: id.engineer, receiverName: 'Synthetic Person 01', receivedAt: '2026-12-08T15:00:00Z', discrepancies: [{ type: 'SHORTAGE', affectedQuantity: '2', description: 'Synthetic short delivery' }] }] },
    200, { ETag: `"delivery-v1.${hex(4)}"` })
    // Communication
    if (path === '/conversations' && method === 'GET') return json(pageOf([conversation]))
    if (path === '/conversations' && method === 'POST') { w.created.push(body); return json({ ...conversation, conversationId: id.conversation }, 201) }
    if (path === `/conversations/${id.conversation}`) return json({ conversation, messages: [...w.messages].reverse(), beforeMessageId: null })
    if (path === `/conversations/${id.conversation}/messages`) {
      w.sends.push(body)
      if (w.sendFailures > 0) { w.sendFailures -= 1; return error(503, 'MESSAGING_UNAVAILABLE') }
      if (!w.messages.some(message => message.messageId === body.clientMessageId)) w.messages.push({ messageId: body.clientMessageId, senderUserId: fixtureId(3), senderName: 'Synthetic Manager', content: body.content, sentAt: new Date().toISOString() })
      return json({ messageId: body.clientMessageId }, 201)
    }
    if (path === `/conversation-contexts/PO/${id.po}/recipients`) return json({ context: conversation.context, ...pageOf([
      { userId: id.engineer, fullName: 'Synthetic Person 01', organizationName: 'Synthetic Buyer Org', supplierOrganizationId: null },
      { userId: fixtureId(942), fullName: 'Synthetic Supplier A', organizationName: 'Synthetic Steel Co', supplierOrganizationId: id.supplierA },
      { userId: fixtureId(943), fullName: 'Synthetic Supplier B', organizationName: 'Synthetic Other Supply', supplierOrganizationId: id.supplierB }]) })
    if (path === '/notifications') return json({ data: w.notifications, nextCursor: null })
    if (path === '/notifications/unread-count') return json({ count: w.notifications.filter(row => !row.isRead).length })
    const noteMatch = path.match(/^\/notifications\/([0-9a-f-]{36})\/(mark-read|destination)$/)
    if (noteMatch) {
      const value = w.notifications.find(row => row.notificationId === noteMatch[1])
      if (noteMatch[2] === 'destination') return json({ resourceType: 'PURCHASE_ORDER', resourceId: id.po, supplier: false })
      value.isRead = true; return route.fulfill({ status: 204 })
    }
    return false
  }
  return state
}

const screens = [
  ['/projects/' + P + '/team', 'Architectural People Directory'],
  ['/projects/' + P + '/tasks', 'Site Execution & Task Kanban'],
  ['/projects/' + P + '/material-requests', 'Construction Demand Gallery'],
  ['/projects/' + P + '/approvals', 'Approval Center'],
  ['/projects/' + P + '/rfqs', 'RFQ & Quotation Oversight'],
  ['/purchase-orders', 'Purchase Orders'],
  ['/deliveries', 'Delivery & Fulfillment'],
  ['/', 'Synthetic Manager'],
  ['/messages', 'Messages Inbox'],
  ['/messages/' + id.conversation, 'PO-SYN-0001 · Synthetic Steel Co'],
  ['/messages/new/PO/' + id.po, 'Assemble Conversation Group'],
  ['/notifications', 'Notifications Center'],
  ['/catalog', 'Material Catalog'],
  ['/rfqs/' + id.rfq + '/quotations', 'Submitted Quotations'],
  ['/quotations/' + id.quoteFull, 'Synthetic Steel Co'],
  ['/rfqs/' + id.rfq + '/quotation-comparison', 'Quotation Comparison'],
]

async function expectNoHorizontalOverflow(page) {
  expect(await page.evaluate(() => document.scrollingElement.scrollWidth - document.scrollingElement.clientWidth)).toBeLessThanOrEqual(0)
}

for (const [size, viewport] of Object.entries(viewports)) {
  for (const language of ['en', 'ar']) {
    test(`Manager reaches all 16 Architectural and Signature screens in ${language} at ${size}`, async ({ page }) => {
      test.setTimeout(120_000)
      const errors = []; page.on('pageerror', error => errors.push(error.message))
      page.on('console', message => { if (message.type() === 'error' && !/Failed to load resource/.test(message.text())) errors.push(message.text()) })
      await page.setViewportSize(viewport)
      await page.addInitScript(value => localStorage.setItem('buildpro.language', value), language)
      await managerWorld(page)
      for (const [path, heading] of screens) {
        await page.goto(path)
        await expect(page.locator('html')).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
        const h1 = page.getByRole('heading', { level: 1 })
        await expect(h1).toHaveCount(1)
        if (language === 'en' || /Synthetic|PO-SYN/.test(heading)) await expect(h1).toContainText(heading)
        else await expect(h1).not.toHaveText(/^\s*$/)
        await expect(page.locator('main [role="alert"]')).toHaveCount(0)
        await expect(page.getByRole('status').filter({ hasText: /Loading|جارٍ تحميل/ })).toHaveCount(0)
        await expectNoHorizontalOverflow(page)
        if (shots) await page.screenshot({ path: `${shots}/${size}-${language}${path.replace(/[/]/g, '_') || '_account'}.png`, fullPage: true })
      }
      expect(errors).toEqual([])
    })
  }
}

test('the rail keeps the current Project areas and their destinations', async ({ page }) => {
  await managerWorld(page)
  await page.goto('/projects/' + P)
  const rail = page.getByRole('navigation', { name: 'Primary navigation' })
  for (const [label, area] of [['Team', 'team'], ['Tasks', 'tasks'], ['Material Requests', 'material-requests'], ['Approval Center', 'approvals'], ['RFQs', 'rfqs']])
    await expect(rail.getByRole('link', { name: label, exact: true })).toHaveAttribute('href', `/projects/${P}/${area}`)
  await rail.getByRole('link', { name: 'Approval Center', exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Approval Center' })).toBeFocused()
  await page.goto('/purchase-orders')
  await expect(rail.getByRole('link', { name: 'Tasks', exact: true })).toHaveAttribute('href', `/projects/${P}/tasks`)
  await page.reload()
  await expect(page.getByRole('heading', { level: 1, name: 'Purchase Orders' })).toBeVisible()
})

test('Team Directory adds an eligible person and explains an unfinished-task removal conflict', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/team`)
  await expect(page.getByRole('list', { name: 'Project members' }).locator(':scope > li')).toHaveCount(2)
  await page.getByRole('group', { name: 'Filter by role' }).getByRole('button', { name: /Site Engineers/ }).click()
  await expect(page.getByRole('list', { name: 'Project members' }).locator(':scope > li')).toHaveCount(1)
  await page.getByRole('banner').getByRole('button', { name: 'Add Member' }).click()
  const drawer = page.getByRole('dialog', { name: 'Add Project Member' })
  await drawer.getByRole('button', { name: 'Add Synthetic Person 02' }).click()
  await expect(drawer.getByRole('button', { name: 'Add Synthetic Person 02' })).toHaveCount(0)
  await drawer.getByRole('button', { name: 'Close', exact: true }).last().click()
  await expect(drawer).toHaveCount(0)
  await expect(page.getByRole('status').filter({ hasText: 'Synthetic Person 02 was added to this Project.' })).toBeVisible()
  await page.getByRole('group', { name: 'Filter by role' }).getByRole('button', { name: /All Members/ }).click()
  await expect(page.getByRole('list', { name: 'Project members' }).locator(':scope > li')).toHaveCount(3)

  state.next = { method: 'DELETE', status: 409, code: 'PROJECT_MEMBER_ASSIGNED_TASK' }
  await page.getByRole('button', { name: 'Remove Synthetic Person 01' }).click()
  await page.getByRole('dialog', { name: 'Remove Project member?' }).getByRole('button', { name: 'Remove Member' }).click()
  const blocked = page.getByRole('dialog', { name: 'Removal blocked' })
  await expect(blocked).toContainText('still has unfinished Tasks')
  await blocked.getByRole('button', { name: 'Understood' }).click()
  await expect(page.getByRole('list', { name: 'Project members' }).locator(':scope > li')).toHaveCount(3)
  const deletes = state.calls.filter(call => call.method === 'DELETE')
  expect(deletes).toHaveLength(1); expect(deletes[0].ifMatch).toMatch(/^"pm-v1\./)
})

test('Demand Gallery filters pending requests and keeps the inspection drawer read-only', async ({ page }) => {
  const state = await managerWorld(page)
  state.world.requests[1].status = 'DRAFT'
  await page.goto(`/projects/${P}/material-requests`)
  await expect(page.getByRole('heading', { level: 1, name: 'Construction Demand Gallery' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)

  const gallery = page.getByRole('list', { name: 'Material Requests' })
  await expect(gallery.locator(':scope > li')).toHaveCount(2)
  await page.getByRole('group', { name: 'Filter by request status' }).getByRole('button', { name: /Pending approval/ }).click()
  await expect(gallery.locator(':scope > li')).toHaveCount(1)
  await gallery.getByRole('button', { name: 'Inspect the request from Synthetic Person 01' }).click()
  const drawer = page.getByRole('dialog')
  await expect(drawer.getByText('Synthetic cement')).toBeVisible()
  await expect(drawer.getByText('Manager read-only monitoring')).toBeVisible()
  await expect(drawer.getByRole('link', { name: 'Review in Approval Center' })).toHaveAttribute('href', `/projects/${P}/approvals/${id.mr1}`)
  await expect(drawer.getByRole('button', { name: /^(Edit|Remove|Add item|Submit for approval|Approve Request|Reject|Request Modification)\b/ })).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(drawer).toHaveCount(0)
  expect(state.calls.filter(call => call.method !== 'GET' && call.path.includes('/material-requests'))).toEqual([])
})

test('Approval Center recovers from a queue outage and clears an emptied queue without writes', async ({ page }) => {
  const state = await managerWorld(page)
  state.world.requests[1].status = 'APPROVED'
  await page.route(url => url.origin === 'https://buildpro.test' &&
    url.pathname === `/api/v1/projects/${P}/material-requests` && url.searchParams.get('status') === 'PENDING_APPROVAL',
  route => route.fulfill({ status: 503, json: { code: 'MATERIAL_REQUEST_UNAVAILABLE' } }), { times: 1 })

  await page.goto(`/projects/${P}/approvals`)
  const queue = page.getByRole('region', { name: 'Approval Center' })
  const pending = queue.getByRole('list', { name: 'Pending decisions' })
  const decisionButtons = page.getByRole('button', { name: /^(Approve Request|Reject|Request Modification)$/ })
  await expect(queue.getByRole('alert')).toContainText('temporarily unavailable')
  await expect(pending).toHaveCount(0)
  await expect(decisionButtons).toHaveCount(0)
  await queue.getByRole('button', { name: 'Try again' }).click()
  await expect(pending.getByRole('button', { name: /Synthetic Person 01/ })).toBeVisible()
  await expect(page.getByRole('heading', { level: 2, name: 'Requested by Synthetic Person 01' })).toBeVisible()

  state.world.requests[0].status = 'APPROVED'
  await page.reload()
  await expect(queue.getByText('No requests awaiting a decision')).toBeVisible()
  await expect(pending).toHaveCount(0)
  await expect(decisionButtons).toHaveCount(0)
  expect(state.calls.filter(call => call.method !== 'GET' && call.path.includes('/material-requests'))).toEqual([])
})

test('Approval Center blocks self-decisions, requires reasons, and recovers from a stale version without losing the comment', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/approvals/${id.mr2}`)
  await expect(page.getByText('You submitted this request, so another Manager must decide it.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Approve Request' })).toBeDisabled()

  await page.getByRole('list', { name: 'Pending decisions' }).getByRole('button', { name: /Synthetic Person 01/ }).click()
  await expect(page).toHaveURL(new RegExp(`/approvals/${id.mr1}$`))
  await expect(page.getByRole('heading', { level: 2, name: 'Requested by Synthetic Person 01' })).toBeVisible()
  await expect(page.locator('.aw-facts')).toContainText('Synthetic slab pour')
  await page.getByRole('button', { name: 'Reject', exact: true }).click()
  let dialog = page.getByRole('dialog', { name: 'Reject Material Request' })
  await dialog.getByRole('button', { name: 'Confirm Decision' }).click()
  await expect(dialog.getByRole('alert')).toContainText('Enter a reason for this decision.')
  await dialog.getByRole('button', { name: 'Cancel' }).click()

  state.world.decisionNext = { status: 412, code: 'MATERIAL_REQUEST_VERSION_CONFLICT', change: value => { value.etag = fixtureTag('mr-v1', 99) } }
  await page.getByRole('button', { name: 'Request Modification' }).click()
  dialog = page.getByRole('dialog', { name: 'Request Modification' })
  await dialog.getByLabel('Decision comment (required)').fill('Synthetic clarification needed')
  await dialog.getByRole('button', { name: 'Confirm Decision' }).click()
  await expect(page.getByRole('alert').filter({ hasText: 'Stale-version conflict' })).toBeVisible()
  await page.getByRole('button', { name: 'Reload Latest' }).click()
  await page.getByRole('button', { name: 'Request Modification' }).click()
  dialog = page.getByRole('dialog', { name: 'Request Modification' })
  await expect(dialog.getByLabel('Decision comment (required)')).toHaveValue('Synthetic clarification needed')
  await dialog.getByRole('button', { name: 'Confirm Decision' }).click()
  await expect(page.getByText('Decision recorded: Modification requested.')).toBeVisible()
  await expect(page.locator('.aw-history')).toContainText('Synthetic clarification needed')
  const posts = state.calls.filter(call => call.method === 'POST' && call.path.includes('/material-requests/'))
  expect(posts.map(call => call.ifMatch)).toEqual([fixtureTag('mr-v1', 1), fixtureTag('mr-v1', 99)])
  expect(posts.every(call => call.csrf === 'synthetic-bound-csrf')).toBe(true)
})

test('BP-04 Approval Center keeps a comment when the Project completes during a decision', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/approvals/${id.mr1}`)
  await page.getByRole('button', { name: 'Reject', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: 'Reject Material Request' })
  const comment = dialog.getByLabel('Decision comment (required)')
  const confirm = dialog.getByRole('button', { name: 'Confirm Decision' })
  await comment.fill('Synthetic Manager comment')
  state.projects[0].status = 'COMPLETED'

  await confirm.click()

  await expect(dialog.getByText('The Project is completed. Decisions are unavailable.')).toBeVisible()
  await expect(comment).toHaveValue('Synthetic Manager comment')
  await expect(confirm).toBeDisabled()
  await dialog.getByRole('button', { name: 'Cancel' }).click()
  await expect(page.getByRole('button', { name: 'Approve Request' })).toBeDisabled()
  expect(state.calls.filter(call => call.method !== 'GET' && call.path.includes('/material-requests/'))).toHaveLength(0)
})

test('BP-04 Approval Center requires explicit confirmation after Project status recovers', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/approvals/${id.mr1}`)
  await page.getByRole('button', { name: 'Approve Request' }).click()
  const dialog = page.getByRole('dialog', { name: 'Approve Material Request' })
  const comment = dialog.getByLabel('Decision comment (optional)')
  const confirm = dialog.getByRole('button', { name: 'Confirm Decision' })
  const decisions = () => state.calls.filter(call => call.method === 'POST' && call.path.endsWith('/approve'))
  await comment.fill('Synthetic verified quantity')
  state.next = { method: 'GET', path: `/api/v1/projects/${P}`, status: 503, code: 'PROJECT_UNAVAILABLE' }

  await confirm.click()
  await expect(dialog.getByRole('alert')).toContainText('temporarily unavailable')
  await expect(comment).toHaveValue('Synthetic verified quantity')
  await expect(confirm).toBeDisabled()
  expect(decisions()).toHaveLength(0)

  await dialog.getByRole('button', { name: 'Try again' }).click()
  await expect(confirm).toBeEnabled()
  expect(decisions()).toHaveLength(0)
  await confirm.click()
  await expect(page.getByText('Decision recorded: Approved.')).toBeVisible()
  expect(decisions().map(call => call.ifMatch)).toEqual([fixtureTag('mr-v1', 1)])
})

test('BP-04 Approval Center does not use another Project as a decision capability', async ({ page }) => {
  const state = await managerWorld(page)
  state.world.requests[0].projectId = fixtureId(77)
  await page.goto(`/projects/${P}/approvals/${id.mr1}`)

  await expect(page.getByText('Material Request unavailable', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Approve Request' })).toBeDisabled()
  expect(state.calls.filter(call => call.method !== 'GET' && call.path.includes('/material-requests/'))).toHaveLength(0)
})

test('Task board creates, inspects, edits and starts Tasks through the server flags', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/tasks`)
  await expect(page.getByRole('region', { name: 'Not started' }).getByRole('listitem')).toHaveCount(2)
  await expect(page.getByRole('region', { name: 'In progress' })).toContainText('Overdue')
  await page.getByRole('group', { name: 'Filter by Site Engineer' }).getByRole('button', { name: /Unassigned/ }).click()
  await expect(page.getByRole('region', { name: 'Not started' }).getByRole('listitem')).toHaveCount(1)
  await page.getByRole('group', { name: 'Task view' }).getByRole('button', { name: 'List' }).click()
  await expect(page.getByRole('table')).toContainText('Synthetic unassigned survey')
  await page.getByRole('group', { name: 'Task view' }).getByRole('button', { name: 'Board' }).click()
  await page.getByRole('group', { name: 'Filter by Site Engineer' }).getByRole('button', { name: /^All/ }).click()

  await page.getByRole('banner').getByRole('button', { name: 'Create Task' }).click()
  const create = page.getByRole('dialog', { name: 'Create Task' })
  await create.getByLabel('Task Title').fill('Synthetic new inspection')
  await create.getByRole('button', { name: 'Create Task' }).click()
  const inspector = page.getByRole('dialog', { name: 'Synthetic new inspection' })
  await expect(inspector).toBeVisible()
  await inspector.getByLabel('Site Engineer').selectOption(id.engineer)
  await inspector.getByRole('button', { name: 'Save Task' }).click()
  await expect(inspector.getByRole('status').filter({ hasText: 'Task details saved.' })).toBeVisible()
  await inspector.getByRole('button', { name: 'Start Task' }).click()
  await page.getByRole('dialog', { name: 'Start Task' }).getByRole('button', { name: 'Start', exact: true }).click()
  await expect(page.getByRole('region', { name: 'In progress' })).toContainText('Synthetic new inspection')
  const writes = state.calls.filter(call => call.method !== 'GET' && call.path.includes('/tasks'))
  expect(writes.map(call => `${call.method} ${call.path.split('/').slice(-1)[0]}`)).toEqual(['POST tasks', `PATCH ${writes[1].path.split('/').at(-1)}`, 'POST start'])
  expect(writes.slice(1).every(call => /^"task-v1\./.test(call.ifMatch))).toBe(true)
})

test('Notifications keep the unread numeral and top-bar indicator in step and open resources without marking them read', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto('/notifications')
  await expect(page.locator('.aw-attention__numeral')).toHaveText('1')
  await expect(page.getByRole('link', { name: 'Notifications (1 unread)' })).toBeVisible()
  await page.getByRole('group', { name: 'Notification view' }).getByRole('button', { name: 'Read', exact: true }).click()
  await expect(page.getByRole('listitem').filter({ hasText: 'A purchase order was issued' })).toBeVisible()
  await page.getByRole('group', { name: 'Notification view' }).getByRole('button', { name: 'Unread' }).click()
  await page.getByRole('button', { name: 'Mark as Read' }).click()
  await expect(page.locator('.aw-attention__numeral')).toHaveText('0')
  await expect(page.getByRole('banner').getByRole('link', { name: 'Notifications', exact: true })).toBeVisible()
  await expect(page.getByText('No unread notifications loaded.')).toBeVisible()
  await page.getByRole('group', { name: 'Notification view' }).getByRole('button', { name: 'All' }).click()
  await page.getByRole('button', { name: 'Open Resource' }).last().click()
  await expect(page).toHaveURL(new RegExp(`/purchase-orders/${id.po}$`))
  expect(state.calls.filter(call => call.path.endsWith('/mark-read'))).toHaveLength(1)
})

test('Conversation retries keep one client message id, and new groups respect one supplier organization', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto('/messages')
  await page.getByRole('group', { name: 'Filter conversations by context' }).getByRole('button', { name: /Purchase Orders/ }).click()
  await page.getByRole('link', { name: /PO-SYN-0001/ }).click()
  await expect(page.getByText('Synthetic opening note')).toBeVisible()
  state.world.sendFailures = 1
  await page.getByLabel('Message', { exact: true }).fill('Synthetic schedule update')
  await page.getByRole('button', { name: /^Send/ }).click()
  await expect(page.getByText(/retrying will not create a duplicate/)).toBeVisible()
  await expect(page.getByLabel('Message', { exact: true })).toHaveValue('Synthetic schedule update')
  await page.getByRole('button', { name: /Retry send/ }).click()
  await expect(page.locator('.aw-message--mine')).toContainText('Synthetic schedule update')
  expect(state.world.sends).toHaveLength(2)
  expect(state.world.sends[0].clientMessageId).toBe(state.world.sends[1].clientMessageId)

  await page.getByRole('button', { name: /2 Participants/ }).click()
  await expect(page.getByRole('dialog', { name: 'Conversation Details' })).toContainText('Synthetic Person 01')
  await page.keyboard.press('Escape')

  await page.goto(`/messages/new/PO/${id.po}`)
  await expect(page.getByRole('button', { name: 'Create Conversation' })).toBeDisabled()
  await page.getByRole('button', { name: /Synthetic Supplier A/ }).click()
  await expect(page.getByRole('button', { name: /Synthetic Supplier B/ })).toBeDisabled()
  await page.getByRole('button', { name: /Synthetic Person 01/ }).click()
  await page.getByRole('button', { name: 'Create Conversation' }).click()
  await expect(page).toHaveURL(new RegExp(`/messages/${id.conversation}$`))
  expect(state.world.created[0]).toEqual({ contextType: 'PO', resourceId: id.po, participantIds: [fixtureId(942), id.engineer] })
})

test('commercial screens separate full-scope and partial offers, persisted and derived states, and stay read-only', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto(`/projects/${P}/rfqs`)
  await expect(page.getByRole('list', { name: 'Submitted quotations' })).toContainText('Full Scope')
  await expect(page.getByRole('list', { name: 'Submitted quotations' })).toContainText('Partial Offer')
  await expect(page.getByRole('list', { name: 'Submitted quotations' })).toContainText('USD 211,300.00')
  await page.goto(`/rfqs/${id.rfq}/quotation-comparison`)
  await expect(page.getByText('Offered total (partial — not equivalent)')).toBeVisible()
  await expect(page.getByRole('table')).toContainText('Supplier did not quote this line')
  await expect(page.getByText('This view does not recommend a supplier.', { exact: false })).toBeVisible()
  await page.goto(`/quotations/${id.quotePartial}`)
  await expect(page.getByText('Partial coverage')).toBeVisible()
  await expect(page.getByRole('table')).toContainText('USD 58,000.00')
  await page.goto('/purchase-orders')
  await expect(page.getByText('Persisted: Issued')).toBeVisible()
  await expect(page.locator('.aw-paper')).toContainText('Derived: Partially fulfilled')
  await expect(page.locator('.aw-paper')).toContainText('USD 111,000.00')
  await page.goto('/deliveries')
  await expect(page.getByText('Shortage · 2 ton')).toBeVisible()
  await expect(page.getByText('1 of 1 lines confirmed')).toBeVisible()
  await expect(page.getByRole('button', { name: /Receive|Dispatch|Confirm/ })).toHaveCount(0)
  expect(state.calls.filter(call => call.method !== 'GET' && !call.path.endsWith('/csrf'))).toHaveLength(0)
})

test('Account shows identity and session expiry without session secrets, and rechecks the session', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto('/')
  await expect(page.getByRole('heading', { level: 1, name: 'Synthetic Manager' })).toBeVisible()
  await expect(page.getByText('Valid session')).toBeVisible()
  expect(await page.content()).not.toContain('synthetic-only')
  const before = state.calls.filter(call => call.path.endsWith('/me')).length
  await page.getByRole('button', { name: 'Check Session' }).click()
  await expect.poll(() => state.calls.filter(call => call.path.endsWith('/me')).length).toBeGreaterThan(before)
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toHaveCount(1)
})

test('Material Catalog is read-only for Managers with search, view modes and a specification drawer', async ({ page }) => {
  const state = await managerWorld(page)
  await page.goto('/catalog')
  await expect(page.getByRole('button', { name: /New material|New category|Edit/i })).toHaveCount(0)
  await page.getByRole('group', { name: 'Catalog view' }).getByRole('button', { name: 'Compact List' }).click()
  await expect(page.getByRole('table')).toContainText('Synthetic cement')
  await page.getByRole('button', { name: 'View specification for Synthetic cement' }).click()
  await expect(page.getByRole('dialog', { name: 'Synthetic cement' })).toContainText('Synthetic specification text')
  await page.keyboard.press('Escape')
  await page.getByLabel('Search materials by name or specification').fill('cement')
  await page.getByRole('search').getByRole('button', { name: 'Search' }).click()
  await expect.poll(() => state.calls.some(call => call.path.endsWith('/materials') && call.query.includes('search=cement'))).toBe(true)
})
