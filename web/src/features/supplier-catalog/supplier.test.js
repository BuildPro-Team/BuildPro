import assert from 'node:assert/strict'
import test from 'node:test'
import { createAuthApi } from '../authentication/authApi.js'
import { createSupplierApi, refreshAfterWrite, supplierMessage } from './supplierApi.js'
import { listingChanges, normalizeName, supplierAffordances, supplierQuery } from './supplierValidation.js'

const ownerId = '0199f2cf-5a5a-7abc-8def-0123456789ab'
const listingId = '0199f2cf-5a5a-7abc-8def-0123456789ac'
const materialId = '0199f2cf-5a5a-7abc-8def-0123456789ad'
const categoryId = '0199f2cf-5a5a-7abc-8def-0123456789ae'
const etag = '"sc-v1.' + 'A'.repeat(43) + '"'
const versioned = { supplierId: ownerId, companyName: 'Fixture', status: 'ACTIVE' }
const listing = { supplierMaterialId: listingId, materialId, supplierProductCode: 'PRIVATE', availabilityStatus: null, productDescription: null }

test('matches Supplier Unicode bounds, controls, nullable PATCH fields, and filter limits', () => {
  assert.equal(normalizeName(' ' + '🏗️'.repeat(100) + '　'), '🏗️'.repeat(100))
  assert.throws(() => normalizeName('🏗️'.repeat(101)))
  for (const name of ['', ' ', 'a\n', 'a\u0085', '\ud800']) assert.throws(() => normalizeName(name))
  assert.throws(() => listingChanges({ supplierProductCode: '\t' }))
  assert.throws(() => listingChanges({ productDescription: 'a\rb' }))
  assert.throws(() => listingChanges({ availabilityStatus: 'UNSPECIFIED' }))
  assert.deepEqual(listingChanges({ supplierProductCode: ' ', availabilityStatus: null, productDescription: ' A\t\nB ' }, listing),
    { supplierProductCode: null, productDescription: 'A\t\nB' })
  const params = new URLSearchParams(supplierQuery({ search: ' 50%_ ', materialCategoryId: categoryId, availabilityStatus: 'UNSPECIFIED' }))
  assert.equal(params.get('search'), '50%_')
  assert.equal(params.get('availabilityStatus'), 'UNSPECIFIED')
  assert.equal(params.get('materialCategoryId'), categoryId)
  assert.throws(() => supplierQuery({ page: 10001 }))
  assert.throws(() => supplierQuery({ search: 'a'.repeat(201) }))
})

test('affordances use roles and an organization hint', () => {
  assert.deepEqual(supplierAffordances({ organizationId: null, roles: ['SUPPLIER', 'PROCUREMENT_OFFICER'] }), { manage: false, discover: false })
  assert.deepEqual(supplierAffordances({ organizationId: ownerId, roles: ['MANAGER'] }), { manage: false, discover: false })
  assert.deepEqual(supplierAffordances({ organizationId: ownerId, roles: ['SUPPLIER'] }), { manage: true, discover: false })
})

test('owner calls share authenticated HTTPS, use route-bound validators, and send lifecycle parent tokens', async () => {
  const outgoing = []
  const auth = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async (url, options) => {
    const path = new URL(url).pathname
    outgoing.push({ path, ...options })
    if (path.endsWith('/auth/csrf')) return Response.json({ requestToken: 'fixture-csrf' })
    return Response.json(path.includes('/materials') ? listing : versioned, { headers: { ETag: etag } })
  } })
  const api = createSupplierApi(auth.authenticated)
  const profile = await api.ownProfile()
  await api.createProfile(' Fixture ')
  await api.renameProfile('Updated', profile.revision)
  await api.setActive(false, profile.revision)
  const item = await api.ownListing(listingId)
  await api.createListing(materialId, { availabilityStatus: null })
  await api.editListing(listingId, { supplierProductCode: null }, item.revision)
  assert.throws(() => api.editListing(listingId, { supplierProductCode: null }, profile.revision))
  const writes = outgoing.filter(item => item.method !== 'GET')
  assert.deepEqual(writes.map(item => [item.method, item.path, item.headers['If-Match'], JSON.parse(item.body)]), [
    ['POST', '/api/v1/suppliers/me', undefined, { companyName: 'Fixture' }],
    ['PATCH', '/api/v1/suppliers/me', etag, { companyName: 'Updated' }],
    ['POST', '/api/v1/suppliers/me/deactivate', undefined, { expectedSupplierRevision: etag.slice(1, -1) }],
    ['POST', '/api/v1/suppliers/me/materials', undefined, { materialId, availabilityStatus: null }],
    ['PATCH', '/api/v1/suppliers/me/materials/' + listingId, etag, { supplierProductCode: null }],
  ])
  assert.ok(writes.every(item => item.headers['X-CSRF-TOKEN'] === 'fixture-csrf'))
  assert.ok(outgoing.every(item => item.credentials === 'same-origin' && item.redirect === 'error' && item.cache === 'no-store'
    && item.headers.Authorization === undefined))
  await assert.rejects(createSupplierApi(async () => ({ data: versioned, etag: 'W/' + etag })).ownProfile(), { code: 'INVALID_RESPONSE' })
})

test('buyer decoders strip private fields and stale writes are never replayed', async () => {
  const data = { ...listing, materialCategoryId: categoryId, materialCategoryName: 'Fixture category', name: 'Fixture material', defaultUnit: 'kg' }
  let writes = 0
  const auth = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async (url, options) => {
    if (url.endsWith('/auth/csrf')) return Response.json({ requestToken: 'fixture-csrf' })
    if (options.method === 'PATCH') {
      ++writes
      return Response.json({
        code: 'SUPPLIER_VERSION_CONFLICT', detail: 'private diagnostic', errors: { companyName: ['private diagnostic'], untrusted: ['marker'] },
      }, { status: 412 })
    }
    if (url.includes('/materials?')) return Response.json({ data: [data], page: { number: 1, size: 25, totalItems: 1, totalPages: 1 } })
    return Response.json(versioned, { headers: { ETag: etag } })
  } })
  const api = createSupplierApi(auth.authenticated)
  const result = await api.buyerListings(ownerId, { availabilityStatus: 'UNSPECIFIED' })
  assert.deepEqual(Object.keys(result.data[0]), ['materialId', 'materialCategoryId', 'materialCategoryName', 'name', 'defaultUnit', 'availabilityStatus'])
  const profile = await api.ownProfile()
  await assert.rejects(api.renameProfile('Other', profile.revision), error => {
    assert.deepEqual(error.fields, ['companyName'])
    assert.doesNotMatch(supplierMessage(error), /private diagnostic/)
    assert.equal(refreshAfterWrite(error), true)
    return error.status === 412
  })
  assert.equal(writes, 1)
})

test('an aborted Supplier read cannot publish data even when the transport resolves', async () => {
  const ctrl = new AbortController()
  let respond
  const pending = createSupplierApi(() => new Promise(resolve => { respond = resolve })).ownProfile(ctrl.signal)
  ctrl.abort()
  respond({ data: versioned, etag })
  await assert.rejects(pending, { name: 'AbortError' })
})
