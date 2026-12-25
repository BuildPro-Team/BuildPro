// Stateful synthetic API for the Procurement Officer and Supplier architectural screens. Every record is invented for
// automated tests; nothing here talks to a real backend or pilot data. Writes require the bound CSRF token and, where
// the real API does, the current If-Match revision. `state.fail` injects one failure for a matching method and path.
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

export const ids = {
  project: fixtureId(1), steel: fixtureId(301), concrete: fixtureId(302), glazing: fixtureId(303), electrical: fixtureId(304),
  rebar: fixtureId(311), readyMix: fixtureId(312), glass: fixtureId(313), cable: fixtureId(314),
  atlas: fixtureId(321), coast: fixtureId(322), request: fixtureId(331), demandRebar: fixtureId(332), demandMix: fixtureId(333),
  rfq: fixtureId(341), lineRebar: fixtureId(342), lineGlass: fixtureId(343), closedRfq: fixtureId(344), newRfq: fixtureId(345),
  quoteAtlas: fixtureId(351), quoteCoast: fixtureId(352), atlasRebar: fixtureId(353), atlasGlass: fixtureId(354), coastRebar: fixtureId(355),
  order: fixtureId(361), orderRebar: fixtureId(362), orderGlass: fixtureId(363), delivered: fixtureId(371), deliveredRebar: fixtureId(372),
  listing: fixtureId(381), supplierQuote: fixtureId(391),
}
const hex = version => version.toString(16).padStart(64, '0')
const page1 = (data, size = 25) => ({ data, page: { number: 1, size, totalItems: data.length, totalPages: data.length ? 1 : 0 } })
const day = offset => new Date(Date.now() + offset * 86400000).toISOString()
const supplierTag = version => `"sc-v1.${'A'.repeat(42)}${'AEIM'[version % 4]}"`

/** Exact quantity (3 dp) × price (4 dp) as the server formats it (scale 7, trailing zeros trimmed). */
export function serverProduct(quantity, price) {
  const scaled = (value, places) => { const [whole, fraction = ''] = value.split('.'); return BigInt(whole + fraction.padEnd(places, '0')) }
  const units = scaled(quantity, 3) * scaled(price, 4)
  const digits = units.toString().padStart(8, '0')
  const fraction = digits.slice(-7).replace(/0+$/u, '')
  return digits.slice(0, -7) + (fraction ? '.' + fraction : '')
}

export async function procurementFixture(page, { roles = ['PROCUREMENT_OFFICER'], supplierProfile = 'ACTIVE' } = {}) {
  const state = await projectsFixture(page, { roles })
  state.members.get(ids.project).push({ projectId: ids.project, userId: state.userId, fullName: 'Synthetic Officer', joinedAt: '2026-10-28T00:00:00Z', buyerRoles: ['PROCUREMENT_OFFICER'], etag: fixtureTag('pm-v1', 90) })
  const categories = [
    { materialCategoryId: ids.steel, name: 'Structural Steel' }, { materialCategoryId: ids.concrete, name: 'Concrete & Cement' },
    { materialCategoryId: ids.glazing, name: 'Architectural Glazing' }, { materialCategoryId: ids.electrical, name: 'Electrical' },
  ]
  const categoryName = id => categories.find(row => row.materialCategoryId === id)?.name
  const materials = [
    { materialId: ids.rebar, materialCategoryId: ids.steel, name: 'Deformed Rebar B500B', defaultUnit: 'ton', specification: 'Grade B500B, 12 m bars', referenced: true },
    { materialId: ids.readyMix, materialCategoryId: ids.concrete, name: 'Ready-mix C30', defaultUnit: 'm3', specification: null, referenced: false },
    { materialId: ids.glass, materialCategoryId: ids.glazing, name: 'Laminated safety glass', defaultUnit: 'm2', specification: '8.8 mm laminated', referenced: false },
    { materialId: ids.cable, materialCategoryId: ids.electrical, name: 'Copper cable 4 mm', defaultUnit: 'm', specification: null, referenced: false },
  ]
  const materialDto = ({ referenced: _referenced, ...row }) => ({ ...row, materialCategoryName: categoryName(row.materialCategoryId) })
  const directory = [{ supplierId: ids.atlas, companyName: 'Atlas Steel Supply' }, { supplierId: ids.coast, companyName: 'Coast Concrete Co.' }]
  const buyerListings = { [ids.atlas]: [{ materialId: ids.rebar, availabilityStatus: 'AVAILABLE' }, { materialId: ids.glass, availabilityStatus: null }], [ids.coast]: [{ materialId: ids.readyMix, availabilityStatus: 'UNAVAILABLE' }] }
  const demand = [
    { materialRequestId: ids.request, materialRequestItemId: ids.demandRebar, materialId: ids.rebar, materialName: 'Deformed Rebar B500B', approvedQuantity: '10.000', availableQuantity: '7.500', unit: 'ton', requiredDeliveryDate: '2027-01-15', specification: 'Grade B500B' },
    { materialRequestId: ids.request, materialRequestItemId: ids.demandMix, materialId: ids.readyMix, materialName: 'Ready-mix C30', approvedQuantity: '20.000', availableQuantity: '0', unit: 'm3', requiredDeliveryDate: null, specification: null },
  ]
  const rfqItems = [
    { rfqItemId: ids.lineRebar, materialId: ids.rebar, materialName: 'Deformed Rebar B500B', requestedQuantity: '7.500', unit: 'ton', requiredDeliveryDate: '2027-01-15', specification: 'Grade B500B' },
    { rfqItemId: ids.lineGlass, materialId: ids.glass, materialName: 'Laminated safety glass', requestedQuantity: '12.000', unit: 'm2', requiredDeliveryDate: null, specification: null },
  ]
  const rfqs = new Map([[ids.rfq, {
    rfqId: ids.rfq, projectId: ids.project, title: 'Structural steel package', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: day(3), createdAt: day(-4),
    items: rfqItems, sources: [{ rfqItemId: ids.lineRebar, materialRequestId: ids.request, materialRequestItemId: ids.demandRebar, allocatedQuantity: '7.500' }],
    suppliers: [{ supplierId: ids.atlas, companyName: 'Atlas Steel Supply', invitedAt: day(-4), status: 'INVITED' }, { supplierId: ids.coast, companyName: 'Coast Concrete Co.', invitedAt: day(-4), status: 'INVITED' }],
    version: 1,
  }]])
  const offers = [
    { quotationId: ids.quoteAtlas, supplierName: 'Atlas Steel Supply', paymentTerms: 'Net 30', items: [
      { quotationItemId: ids.atlasRebar, rfqItemId: ids.lineRebar, materialName: 'Deformed Rebar B500B', unit: 'ton', offeredQuantity: '7.500', unitPrice: '640.5', estimatedDeliveryDays: 5 },
      { quotationItemId: ids.atlasGlass, rfqItemId: ids.lineGlass, materialName: 'Laminated safety glass', unit: 'm2', offeredQuantity: '12.000', unitPrice: '85.2575', estimatedDeliveryDays: 9 }] },
    { quotationId: ids.quoteCoast, supplierName: 'Coast Concrete Co.', paymentTerms: null, items: [
      { quotationItemId: ids.coastRebar, rfqItemId: ids.lineRebar, materialName: 'Deformed Rebar B500B', unit: 'ton', offeredQuantity: '5.000', unitPrice: '655', estimatedDeliveryDays: null }] },
  ]
  const remaining = { [ids.lineRebar]: '7.500', [ids.lineGlass]: '12.000' }
  const data = {
    rfqs, comparisonVersion: 1, orders: [], profile: supplierProfile === 'ABSENT' ? null : { supplierId: ids.atlas, companyName: 'Atlas Steel Supply', status: supplierProfile, version: 1 },
    listings: [{ supplierMaterialId: ids.listing, materialId: ids.rebar, supplierProductCode: 'RB-500', availabilityStatus: 'AVAILABLE', productDescription: 'Bundled 12 m bars', version: 1 }],
    quote: null, fulfillmentVersion: 1,
    lines: [
      { purchaseOrderItemId: ids.orderRebar, materialName: 'Deformed Rebar B500B', unit: 'ton', specification: 'Grade B500B', orderedQuantity: '7.500', shippedQuantity: '5.000', receivedQuantity: '5.000', acceptedQuantity: '4.500', remainingQuantity: '2.500', availableToShip: '2.500' },
      { purchaseOrderItemId: ids.orderGlass, materialName: 'Laminated safety glass', unit: 'm2', specification: null, orderedQuantity: '6.000', shippedQuantity: '6.000', receivedQuantity: '0', acceptedQuantity: '0', remainingQuantity: '0', availableToShip: '0' },
    ],
    shipments: new Map([[ids.delivered, { deliveryId: ids.delivered, status: 'DELIVERED', expectedDeliveryDate: '2026-12-01', dispatchedAt: day(-12), deliveredAt: day(-10), version: 1,
      items: [{ deliveryItemId: ids.deliveredRebar, purchaseOrderItemId: ids.orderRebar, materialName: 'Deformed Rebar B500B', unit: 'ton', specification: 'Grade B500B', shippedQuantity: '5.000',
        receivedQuantity: '5.000', acceptedQuantity: '4.500', receivedByUserId: fixtureId(60), receiverName: 'Synthetic Site Engineer', receivedAt: day(-9),
        discrepancies: [{ type: 'DAMAGED', affectedQuantity: '0.500', description: 'Bent bars' }] }] }]]),
    serial: 400,
  }
  state.data = data
  state.fail = null
  const order = { purchaseOrderId: ids.order, poNumber: 'PO-2026-0042', rfqTitle: 'Structural steel package', supplierName: 'Atlas Steel Supply' }

  const rfqDto = rfq => ({ ...rfq, version: undefined, canEdit: rfq.status === 'DRAFT', canIssue: rfq.status === 'DRAFT', canCancel: rfq.status !== 'CANCELLED' && rfq.rfqId !== ids.rfq })
  const rfqTag = rfq => `"rfq-v1.${hex(rfq.version)}"`
  const comparison = () => ({ rfqId: ids.rfq, title: 'Structural steel package', rfqStatus: rfqs.get(ids.rfq).status, currencyCode: 'ILS', submissionDeadline: rfqs.get(ids.rfq).submissionDeadline, canIssue: rfqs.get(ids.rfq).status === 'ISSUED',
    demand: rfqItems.map(item => ({ rfqItemId: item.rfqItemId, materialName: item.materialName, unit: item.unit, requestedQuantity: item.requestedQuantity, remainingQuantity: remaining[item.rfqItemId], requiredDeliveryDate: item.requiredDeliveryDate, specification: item.specification })),
    offers })
  const profileDto = () => ({ supplierId: data.profile.supplierId, companyName: data.profile.companyName, status: data.profile.status })
  const listingDto = ({ version: _version, ...row }) => row
  const summary = shipment => ({ deliveryId: shipment.deliveryId, order, status: shipment.status, expectedDeliveryDate: shipment.expectedDeliveryDate, dispatchedAt: shipment.dispatchedAt, deliveredAt: shipment.deliveredAt, itemCount: shipment.items.length, confirmedCount: shipment.items.filter(item => item.receivedAt).length })
  const shipmentDetail = shipment => ({ shipment: summary(shipment), items: shipment.items, fulfillment: data.lines, canSetExpectedDate: shipment.status === 'PREPARING', canDispatch: shipment.status === 'PREPARING', canMarkDelivered: shipment.status === 'DISPATCHED', canReceive: false })
  const deliveryTag = version => `"delivery-v1.${hex(version)}"`
  const workspace = () => ({ rfqId: ids.rfq, title: 'Structural steel package', currencyCode: 'ILS', submissionDeadline: rfqs.get(ids.rfq).submissionDeadline, items: rfqItems, quotationId: data.quote?.quotationId ?? null, canCreate: !data.quote })
  const quoteDto = () => ({ ...data.quote, version: undefined, canEdit: data.quote.status === 'DRAFT', canSubmit: data.quote.status === 'DRAFT' && data.quote.items.length > 0 })
  const quoteTag = () => `"quote-v1.${hex(data.quote.version)}"`

  state.before = async context => (await handle(context)) !== false
  // The shared fixture answers every path ending in /me as the session endpoint; supplier profile paths
  // (/api/v1/suppliers/me…) get their own, later-registered route, which Playwright consults first.
  await page.route(url => url.pathname.startsWith('/api/v1/suppliers/me'), async route => {
    const request = route.request(); const url = new URL(request.url()); const method = request.method()
    const body = request.postData() ? request.postDataJSON() : null
    state.calls.push({ path: url.pathname, query: url.searchParams.toString(), method, body, ifMatch: request.headers()['if-match'], csrf: request.headers()['x-csrf-token'] })
    const json = (value, status = 200, headers = {}) => route.fulfill({ status, contentType: 'application/json', headers: { 'Cache-Control': 'no-store', ...headers }, body: JSON.stringify(value) })
    const error = (status, code) => json({ status, code, requestId: 'synthetic-browser-request' }, status)
    if ((await handle({ route, url, method, body, json, error })) === false) await error(404, 'RESOURCE_NOT_FOUND')
  })
  async function handle({ route, url, method, body, json, error }) {
    const path = url.pathname.replace('/api/v1', '')
    const headers = route.request().headers()
    const ifMatch = headers['if-match']
    const write = method !== 'GET'
    if (state.fail && state.fail.method === method && (state.fail.path === path || (state.fail.path instanceof RegExp && state.fail.path.test(path)))) {
      const failure = state.fail; state.fail = null
      return error(failure.status, failure.code)
    }
    if (write && headers['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
    const reply = (value, status = 200, extra = {}) => json(value, status, extra)
    const isSupplier = state.roles.includes('SUPPLIER')

    if (path === '/dashboard') {
      const role = url.searchParams.get('role')
      if (role === 'PROCUREMENT_OFFICER' && !isSupplier) return reply({ role, counts: { approvedRequests: 9, draftRfqs: 2, openRfqs: 1, submittedQuotations: 2, issuedOrders: 3, ordersAwaitingFulfillment: 1 }, preview: [{ id: ids.rfq, title: 'Structural steel package' }] })
      if (role === 'SUPPLIER' && isSupplier) return reply({ role, counts: { issuedInvitations: 4, openInvitations: 1, draftQuotations: 1, submittedQuotations: 2, issuedOrders: 1, preparingShipments: 1, inTransitShipments: 2, deliveredShipments: 3 }, preview: [{ id: ids.rfq, title: 'Structural steel package' }] })
      return error(403, 'ACCESS_DENIED')
    }
    // Shared catalog (all business roles read; Procurement Officers write).
    if (path === '/material-categories') {
      if (method === 'GET') return reply(page1(categories, 100))
      const created = { materialCategoryId: fixtureId(data.serial++), name: body.name }
      categories.push(created); return reply(created, 201, { ETag: fixtureTag('mc-v1', 1) })
    }
    if (path.startsWith('/material-categories/')) {
      const category = categories.find(row => row.materialCategoryId === path.split('/')[2])
      if (!category) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'PATCH') category.name = body.name
      return reply(category, 200, { ETag: fixtureTag('mc-v1', 2) })
    }
    if (path === '/materials') {
      if (method === 'GET') {
        const search = (url.searchParams.get('search') ?? '').toLowerCase(); const category = url.searchParams.get('materialCategoryId')
        const rows = materials.filter(row => row.name.toLowerCase().includes(search) && (!category || row.materialCategoryId === category)).map(materialDto)
        const size = Number(url.searchParams.get('pageSize') ?? 25)
        return reply({ data: rows.slice(0, size), page: { number: 1, size, totalItems: rows.length, totalPages: rows.length ? Math.ceil(rows.length / size) : 0 } })
      }
      if (state.roles.includes('SUPPLIER')) return error(403, 'ACCESS_DENIED')
      const created = { materialId: fixtureId(data.serial++), materialCategoryId: body.materialCategoryId, name: body.name, defaultUnit: body.defaultUnit, specification: body.specification ?? null, referenced: false }
      materials.push(created); return reply(materialDto(created), 201, { ETag: fixtureTag('m-v1', 1) })
    }
    if (path.startsWith('/materials/')) {
      const material = materials.find(row => row.materialId === path.split('/')[2])
      if (!material) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'PATCH') {
        if (ifMatch !== fixtureTag('m-v1', 1)) return error(412, 'PRECONDITION_FAILED')
        if (material.referenced) return error(409, 'MATERIAL_REFERENCED_IMMUTABLE')
        Object.assign(material, body)
      }
      return reply(materialDto(material), 200, { ETag: fixtureTag('m-v1', 1) })
    }
    // Buyer supplier directory.
    if (path === '/suppliers') {
      const search = (url.searchParams.get('search') ?? '').toLowerCase(); const category = url.searchParams.get('materialCategoryId')
      const rows = directory.filter(row => row.companyName.toLowerCase().includes(search) && (!category || (buyerListings[row.supplierId] ?? []).some(item => materials.find(m => m.materialId === item.materialId)?.materialCategoryId === category)))
      return reply(page1(rows, Number(url.searchParams.get('pageSize') ?? 25)))
    }
    const buyerSupplier = path.match(/^\/suppliers\/([0-9a-f-]{36})(\/materials)?$/u)
    if (buyerSupplier) {
      const supplier = directory.find(row => row.supplierId === buyerSupplier[1])
      if (!supplier) return error(404, 'RESOURCE_NOT_FOUND')
      if (!buyerSupplier[2]) return reply(supplier)
      const availability = url.searchParams.get('availabilityStatus')
      const rows = buyerListings[supplier.supplierId].filter(row => !availability || (row.availabilityStatus ?? 'UNSPECIFIED') === availability).map(row => {
        const material = materialDto(materials.find(m => m.materialId === row.materialId))
        return { materialId: material.materialId, materialCategoryId: material.materialCategoryId, materialCategoryName: material.materialCategoryName, name: material.name, defaultUnit: material.defaultUnit, availabilityStatus: row.availabilityStatus }
      })
      return reply(page1(rows, Number(url.searchParams.get('pageSize') ?? 25)))
    }
    // Supplier own profile and listings.
    if (path === '/suppliers/me') {
      if (method === 'GET') return data.profile ? reply(profileDto(), 200, { ETag: supplierTag(data.profile.version) }) : error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'POST') { data.profile = { supplierId: ids.atlas, companyName: body.companyName, status: 'ACTIVE', version: 1 }; return reply(profileDto(), 201, { ETag: supplierTag(1) }) }
      if (ifMatch !== supplierTag(data.profile.version)) return error(412, 'SUPPLIER_VERSION_CONFLICT')
      data.profile.companyName = body.companyName; data.profile.version++
      return reply(profileDto(), 200, { ETag: supplierTag(data.profile.version) })
    }
    if (path === '/suppliers/me/activate' || path === '/suppliers/me/deactivate') {
      if (body.expectedSupplierRevision !== supplierTag(data.profile.version).slice(1, -1)) return error(409, 'SUPPLIER_VERSION_CONFLICT')
      data.profile.status = path.endsWith('/activate') ? 'ACTIVE' : 'INACTIVE'; data.profile.version++
      return reply(profileDto(), 200, { ETag: supplierTag(data.profile.version) })
    }
    if (path === '/suppliers/me/materials') {
      if (method === 'GET') {
        const availability = url.searchParams.get('availabilityStatus'); const material = url.searchParams.get('materialId')
        const rows = data.listings.filter(row => (!availability || (row.availabilityStatus ?? 'UNSPECIFIED') === availability) && (!material || row.materialId === material)).map(listingDto)
        const size = Number(url.searchParams.get('pageSize') ?? 25)
        return reply({ data: rows.slice(0, size), page: { number: 1, size, totalItems: rows.length, totalPages: rows.length ? Math.ceil(rows.length / size) : 0 } })
      }
      if (data.profile?.status !== 'ACTIVE') return error(409, 'SUPPLIER_INACTIVE')
      if (data.listings.some(row => row.materialId === body.materialId)) return error(409, 'SUPPLIER_MATERIAL_EXISTS')
      const created = { supplierMaterialId: fixtureId(data.serial++), materialId: body.materialId, supplierProductCode: body.supplierProductCode ?? null, availabilityStatus: body.availabilityStatus ?? null, productDescription: body.productDescription ?? null, version: 1 }
      data.listings.push(created)
      return reply(listingDto(created), 201, { ETag: supplierTag(1) })
    }
    const ownListing = path.match(/^\/suppliers\/me\/materials\/([0-9a-f-]{36})$/u)
    if (ownListing) {
      const listing = data.listings.find(row => row.supplierMaterialId === ownListing[1])
      if (!listing) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'PATCH') {
        if (ifMatch !== supplierTag(listing.version)) return error(412, 'SUPPLIER_VERSION_CONFLICT')
        Object.assign(listing, body); listing.version++
      }
      return reply(listingDto(listing), 200, { ETag: supplierTag(listing.version) })
    }
    // Buyer RFQs.
    if (path === `/projects/${ids.project}/rfqs`) {
      if (method === 'GET') return reply({ ...page1([...rfqs.values()].filter(row => row.projectId === ids.project).map(row => ({ rfqId: row.rfqId, title: row.title, currencyCode: row.currencyCode, status: row.status, submissionDeadline: row.submissionDeadline }))), canCreate: true })
      const items = body.sources.map(source => { const line = demand.find(row => row.materialRequestItemId === source.materialRequestItemId); return { rfqItemId: fixtureId(data.serial++), materialId: line.materialId, materialName: line.materialName, requestedQuantity: source.allocatedQuantity, unit: line.unit, requiredDeliveryDate: line.requiredDeliveryDate, specification: line.specification } })
      const created = { rfqId: ids.newRfq, projectId: ids.project, title: body.title, currencyCode: body.currencyCode, status: 'DRAFT', submissionDeadline: body.submissionDeadline, createdAt: new Date().toISOString(), items,
        sources: body.sources.map((source, index) => ({ rfqItemId: items[index].rfqItemId, materialRequestId: ids.request, materialRequestItemId: source.materialRequestItemId, allocatedQuantity: source.allocatedQuantity })),
        suppliers: body.supplierIds.map(id => ({ supplierId: id, companyName: directory.find(row => row.supplierId === id).companyName, invitedAt: new Date().toISOString(), status: 'PENDING' })), version: 1 }
      rfqs.set(created.rfqId, created)
      return reply(rfqDto(created), 201, { ETag: rfqTag(created) })
    }
    if (path === `/projects/${ids.project}/rfq-source-items`) return reply(page1(demand))
    const buyerRfq = path.match(/^\/rfqs\/([0-9a-f-]{36})(?:\/(issue|cancel|quotations|quotation-comparison|purchase-orders))?$/u)
    if (buyerRfq && !isSupplier) {
      const rfq = rfqs.get(buyerRfq[1]); const action = buyerRfq[2]
      if (!rfq) return error(404, 'RESOURCE_NOT_FOUND')
      if (action === 'quotations') return reply({ rfqId: rfq.rfqId, title: rfq.title, rfqStatus: rfq.status, currencyCode: rfq.currencyCode, ...page1(rfq.rfqId === ids.rfq ? offers.map(offer => ({ quotationId: offer.quotationId, supplierName: offer.supplierName, submittedAt: day(-1), itemCount: offer.items.length })) : []) })
      if (action === 'quotation-comparison') return reply(comparison(), 200, { ETag: `"po-selection-v1.${hex(data.comparisonVersion)}"` })
      if (action === 'purchase-orders') {
        if (ifMatch !== `"po-selection-v1.${hex(data.comparisonVersion)}"`) return error(412, 'PO_VERSION_CONFLICT')
        const offer = offers.find(row => row.quotationId === body.quotationId)
        const lines = body.items.map(item => { const line = offer.items.find(row => row.quotationItemId === item.quotationItemId); return { line, quantity: item.orderedQuantity } })
        const items = lines.map(({ line, quantity }, index) => ({ purchaseOrderItemId: fixtureId(500 + index), materialName: line.materialName, unit: line.unit, orderedQuantity: quantity, unitPrice: line.unitPrice, lineTotal: serverProduct(quantity, line.unitPrice), estimatedDeliveryDays: line.estimatedDeliveryDays, specification: null }))
        const total = items.map(item => item.lineTotal).reduce((sum, value) => { const scale = 7; const toUnits = text => { const [w, f = ''] = text.split('.'); return BigInt(w + f.padEnd(scale, '0')) }; const units = toUnits(sum) + toUnits(value); const digits = units.toString().padStart(scale + 1, '0'); const fraction = digits.slice(-scale).replace(/0+$/u, ''); return digits.slice(0, -scale) + (fraction ? '.' + fraction : '') }, '0')
        for (const { line, quantity } of lines) remaining[line.rfqItemId] = (Number(remaining[line.rfqItemId]) - Number(quantity)).toFixed(3)
        data.comparisonVersion++
        const created = { order: { purchaseOrderId: fixtureId(599), poNumber: 'PO-2026-0101', rfqTitle: rfq.title, supplierName: offer.supplierName, currencyCode: 'ILS', status: 'ISSUED', orderedAt: new Date().toISOString() }, items, total, paymentTerms: offer.paymentTerms }
        data.orders.push({ body, created })
        return reply(created, 201)
      }
      if (method === 'GET') return reply(rfqDto(rfq), 200, { ETag: rfqTag(rfq) })
      if (ifMatch !== rfqTag(rfq)) return error(412, 'RFQ_VERSION_CONFLICT')
      if (method === 'PUT') { Object.assign(rfq, { title: body.title, currencyCode: body.currencyCode, submissionDeadline: body.submissionDeadline }) }
      if (action === 'issue') rfq.status = 'ISSUED'
      if (action === 'cancel') rfq.status = 'CANCELLED'
      rfq.version++
      return reply(rfqDto(rfq), 200, { ETag: rfqTag(rfq) })
    }
    // Supplier RFQ invitations, quotations, orders and shipments.
    if (path === '/supplier/rfqs') return reply(page1([
      { rfqId: ids.rfq, title: 'Structural steel package', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: rfqs.get(ids.rfq).submissionDeadline },
      { rfqId: ids.closedRfq, title: 'Closed glazing tender', currencyCode: 'USD', status: 'ISSUED', submissionDeadline: day(-2) }]))
    if (path === `/supplier/rfqs/${ids.rfq}`) return reply({ rfqId: ids.rfq, title: 'Structural steel package', currencyCode: 'ILS', status: 'ISSUED', submissionDeadline: rfqs.get(ids.rfq).submissionDeadline, items: rfqItems })
    if (path === `/supplier/rfqs/${ids.closedRfq}/quotations`) return reply({ rfqId: ids.closedRfq, title: 'Closed glazing tender', currencyCode: 'USD', submissionDeadline: day(-2), items: [], quotationId: null, canCreate: false })
    if (path === `/supplier/rfqs/${ids.rfq}/quotations`) {
      if (method === 'GET') return reply(workspace())
      data.quote = { quotationId: ids.supplierQuote, rfqId: ids.rfq, status: 'DRAFT', currencyCode: body.currencyCode, paymentTerms: body.paymentTerms, createdAt: new Date().toISOString(), submittedAt: null, version: 1,
        items: body.items.map((item, index) => ({ quotationItemId: fixtureId(450 + index), rfqItemId: item.rfqItemId, materialName: rfqItems.find(row => row.rfqItemId === item.rfqItemId).materialName, unit: rfqItems.find(row => row.rfqItemId === item.rfqItemId).unit, offeredQuantity: item.offeredQuantity, unitPrice: item.unitPrice, estimatedDeliveryDays: item.estimatedDeliveryDays })) }
      state.quoteBodies = [...(state.quoteBodies ?? []), body]
      return reply(quoteDto(), 201, { ETag: quoteTag() })
    }
    const supplierQuote = path.match(/^\/supplier\/quotations\/([0-9a-f-]{36})(\/submit)?$/u)
    if (supplierQuote) {
      if (!data.quote || data.quote.quotationId !== supplierQuote[1]) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'GET') return reply(quoteDto(), 200, { ETag: quoteTag() })
      if (ifMatch !== quoteTag()) return error(412, 'QUOTATION_VERSION_CONFLICT')
      if (data.quote.status !== 'DRAFT') return error(409, 'QUOTATION_IMMUTABLE')
      if (supplierQuote[2]) { data.quote.status = 'SUBMITTED'; data.quote.submittedAt = new Date().toISOString() }
      else { state.quoteBodies.push(body); data.quote.paymentTerms = body.paymentTerms; data.quote.items = body.items.map((item, index) => ({ quotationItemId: fixtureId(460 + index), rfqItemId: item.rfqItemId, materialName: rfqItems.find(row => row.rfqItemId === item.rfqItemId).materialName, unit: rfqItems.find(row => row.rfqItemId === item.rfqItemId).unit, offeredQuantity: item.offeredQuantity, unitPrice: item.unitPrice, estimatedDeliveryDays: item.estimatedDeliveryDays })) }
      data.quote.version++
      return reply(quoteDto(), 200, { ETag: quoteTag() })
    }
    const orderSummary = { ...order, currencyCode: 'ILS', status: 'ISSUED', orderedAt: day(-15) }
    if (path === '/supplier/purchase-orders') return reply(page1([orderSummary]))
    if (path === `/supplier/purchase-orders/${ids.order}`) return reply({ order: orderSummary, total: '5315.25', paymentTerms: 'Net 30', items: [
      { purchaseOrderItemId: ids.orderRebar, materialName: 'Deformed Rebar B500B', unit: 'ton', orderedQuantity: '7.500', unitPrice: '640.5', lineTotal: '4803.75', estimatedDeliveryDays: 5, specification: 'Grade B500B' },
      { purchaseOrderItemId: ids.orderGlass, materialName: 'Laminated safety glass', unit: 'm2', orderedQuantity: '6.000', unitPrice: '85.25', lineTotal: '511.5', estimatedDeliveryDays: 9, specification: null }] })
    if (path === `/supplier/purchase-orders/${ids.order}/deliveries`) {
      const view = () => ({ order, lines: data.lines, shipments: [...data.shipments.values()].map(summary), canCreate: data.lines.some(line => Number(line.availableToShip) > 0) })
      if (method === 'GET') return reply(view(), 200, { ETag: deliveryTag(data.fulfillmentVersion) })
      if (ifMatch !== deliveryTag(data.fulfillmentVersion)) return error(412, 'DELIVERY_VERSION_CONFLICT')
      for (const item of body.items) { const line = data.lines.find(row => row.purchaseOrderItemId === item.purchaseOrderItemId); if (Number(item.shippedQuantity) > Number(line.availableToShip)) return error(409, 'DELIVERY_SHIPMENT_CAPACITY') }
      const created = { deliveryId: fixtureId(data.serial++), status: 'PREPARING', expectedDeliveryDate: body.expectedDeliveryDate, dispatchedAt: null, deliveredAt: null, version: 1,
        items: body.items.map((item, index) => { const line = data.lines.find(row => row.purchaseOrderItemId === item.purchaseOrderItemId); return { deliveryItemId: fixtureId(data.serial + 50 + index), purchaseOrderItemId: line.purchaseOrderItemId, materialName: line.materialName, unit: line.unit, specification: line.specification, shippedQuantity: item.shippedQuantity, receivedQuantity: null, acceptedQuantity: null, receivedByUserId: null, receiverName: null, receivedAt: null, discrepancies: [] } }) }
      for (const item of body.items) { const line = data.lines.find(row => row.purchaseOrderItemId === item.purchaseOrderItemId); line.availableToShip = (Number(line.availableToShip) - Number(item.shippedQuantity)).toFixed(3) }
      data.shipments.set(created.deliveryId, created); data.fulfillmentVersion++
      state.shipmentBodies = [...(state.shipmentBodies ?? []), body]
      return reply(shipmentDetail(created), 201, { ETag: deliveryTag(created.version) })
    }
    if (path === '/supplier/deliveries') return reply(page1([...data.shipments.values()].map(summary)))
    const shipmentPath = path.match(/^\/supplier\/deliveries\/([0-9a-f-]{36})(?:\/(expected-date|dispatch|deliver))?$/u)
    if (shipmentPath) {
      const shipment = data.shipments.get(shipmentPath[1])
      if (!shipment) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'GET') return reply(shipmentDetail(shipment), 200, { ETag: deliveryTag(shipment.version) })
      if (ifMatch !== deliveryTag(shipment.version)) return error(412, 'DELIVERY_VERSION_CONFLICT')
      if (shipmentPath[2] === 'expected-date') { if (shipment.status !== 'PREPARING') return error(409, 'DELIVERY_STATE_CONFLICT'); shipment.expectedDeliveryDate = body.expectedDeliveryDate }
      if (shipmentPath[2] === 'dispatch') { shipment.status = 'DISPATCHED'; shipment.dispatchedAt = new Date().toISOString() }
      if (shipmentPath[2] === 'deliver') { shipment.status = 'DELIVERED'; shipment.deliveredAt = new Date().toISOString() }
      shipment.version++
      return reply(shipmentDetail(shipment), 200, { ETag: deliveryTag(shipment.version) })
    }
    return false
  }
  return state
}

export const writes = state => state.calls.filter(call => call.method !== 'GET')
