// Opt-in test against the isolated HTTPS API/Vite fixture. Never print fixture values.
import assert from 'node:assert/strict'
import { readFile, stat } from 'node:fs/promises'
import { preview } from 'vite'
import { createAuthApi } from '../src/features/authentication/authApi.js'
import { createSupplierApi } from '../src/features/supplier-catalog/supplierApi.js'
import { createCatalogApi } from '../src/features/material-management/catalogApi.js'

const origin = 'https://localhost:55519'
async function fixture() {
  const file = process.env.BUILDPRO_LIVE_FIXTURE_FILE
  assert.ok(file && process.env.BUILDPRO_API_ORIGIN === 'https://127.0.0.1:55518', 'Use the isolated HTTPS fixture.')
  assert.ok(((await stat(file)).mode & 0o077) === 0, 'Fixture permissions must be owner-only.')
  const data = JSON.parse(await readFile(file, 'utf8'))
  assert.equal(data.disposableDatabase, 'buildpro_test_clients18')
  for (const key of ['supplier', 'supplierTwo', 'procurementOfficer', 'manager']) {
    const user = data.accounts[key]
    assert.ok(user?.email.endsWith('@buildpro.test') && user.password.length >= 32, 'Use disposable synthetic accounts.')
  }
  return data.accounts
}

async function session(account) {
  const cookies = new Map()
  let secureSessionCookie = false
  const fetchImpl = async (url, options = {}) => {
    assert.ok(new URL(url).origin === origin, 'Requests must remain on the trusted Web origin.')
    const headers = new Headers(options.headers)
    assert.ok(!headers.has('authorization'), 'Web transport uses cookies.')
    headers.set('Cookie', [...cookies.values()].join('; '))
    const response = await fetch(url, { ...options, headers, redirect: 'error' })
    for (const cookie of response.headers.getSetCookie()) {
      const pair = cookie.split(';')[0], name = pair.split('=')[0]
      if (name === '__Host-buildpro-session' && /; Secure/iu.test(cookie) && /; HttpOnly/iu.test(cookie)) secureSessionCookie = true
      if (pair.endsWith('=')) cookies.delete(name)
      else cookies.set(name, pair)
    }
    if (new URL(url).pathname.startsWith('/api/v1/suppliers')) {
      assert.ok(response.headers.get('Cache-Control')?.includes('no-store'), 'Supplier responses must be no-store.')
    }
    return response
  }
  const auth = createAuthApi({ origin, fetchImpl })
  await auth.login(account.email, account.password)
  assert.ok(secureSessionCookie, 'Login must set a Secure, HttpOnly session cookie.')
  return { auth, request: fetchImpl, api: createSupplierApi(auth.authenticated), catalog: createCatalogApi({ origin, fetchImpl }) }
}

async function check(accounts) {
  const owner = await session(accounts.supplier)
  const other = await session(accounts.supplierTwo)
  const buyer = await session(accounts.procurementOfficer)
  const manager = await session(accounts.manager)
  const missingCsrf = await owner.request(origin + '/api/v1/suppliers/me', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ companyName: 'Rejected' }),
  })
  assert.equal(missingCsrf.status, 400)
  assert.equal((await missingCsrf.json()).code, 'AUTH_CSRF_INVALID')

  let profile = await owner.api.createProfile('Test North Supplier')
  const previous = profile
  profile = await owner.api.renameProfile('Test Renamed Supplier', profile.revision)
  await assert.rejects(owner.api.renameProfile('Test Stale', previous.revision), { status: 412 })
  const materials = await owner.catalog.listMaterials({ pageSize: 2 })
  const material = materials.data[0]
  const listing = await owner.api.createListing(material.materialId, {
    supplierProductCode: 'SYNTHETIC-SKU', productDescription: 'Synthetic private text', availabilityStatus: 'AVAILABLE',
  })
  const item = await owner.api.ownListing(listing.resource.supplierMaterialId)
  await owner.api.editListing(item.resource.supplierMaterialId, { availabilityStatus: null }, item.revision)
  await other.api.createProfile('Test Other Supplier')
  await assert.rejects(other.api.ownListing(item.resource.supplierMaterialId), { status: 404 })
  await assert.rejects(buyer.api.ownProfile(), { status: 403 })
  await assert.rejects(manager.api.directory({}), { status: 403 })

  const result = await buyer.api.directory({ search: 'Renamed', materialId: material.materialId, availabilityStatus: 'UNSPECIFIED' })
  assert.equal(result.data.length, 1)
  assert.equal((await buyer.api.buyerProfile(profile.resource.supplierId)).supplierId, profile.resource.supplierId)
  const items = await buyer.api.buyerListings(profile.resource.supplierId, {})
  assert.deepEqual(Object.keys(items.data[0]), ['materialId', 'materialCategoryId', 'materialCategoryName', 'name', 'defaultUnit', 'availabilityStatus'])
  assert.equal(items.data[0].availabilityStatus, null)
  profile = await owner.api.setActive(false, profile.revision)
  await assert.rejects(buyer.api.buyerProfile(profile.resource.supplierId), { status: 404 })
  assert.equal((await owner.api.ownListings({})).data.length, 1)
  await owner.api.setActive(true, profile.revision)
  assert.equal((await buyer.api.buyerProfile(profile.resource.supplierId)).supplierId, profile.resource.supplierId)
  await owner.auth.logout()
  await assert.rejects(owner.api.ownProfile(), { status: 401 })
}

let server
try {
  const accounts = await fixture()
  server = await preview({ logLevel: 'silent', preview: { host: 'localhost', port: 55519, strictPort: true } })
  await check(accounts)
  console.log('PASS — Supplier Catalog via verified HTTPS Web proxy, real cookies and CSRF, PostgreSQL role and organization isolation, conditional writes and logout.')
} catch (error) {
  const position = error.stack?.split('\n').find(line => /supplier-live\.mjs:\d+/u.test(line))?.match(/supplier-live\.mjs:\d+/u)?.[0]
  console.error('FAIL — Supplier HTTPS fixture check.', position ?? '')
  process.exitCode = 1
} finally {
  await server?.close()
}
