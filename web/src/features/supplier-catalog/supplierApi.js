import { listingChanges, normalizeName, supplierId, supplierQuery, SupplierValidationError } from './supplierValidation.js'

const root = '/suppliers'
const profile = root + '/me'
const listings = profile + '/materials'
const etagPattern = /^"sc-v1\.[A-Za-z0-9_-]{42}[AEIMQUYcgkosw048]"$/u
const problemFields = Object.freeze(['companyName', 'materialId', 'supplierProductCode', 'availabilityStatus',
  'productDescription', 'expectedSupplierRevision', 'search', 'materialCategoryId', 'page', 'pageSize'])

function invalidResponse() {
  return Object.assign(new Error('The supplier service returned an invalid response.'), { code: 'INVALID_RESPONSE' })
}

function uuid(value) {
  try { return supplierId(value, 'id') } catch { throw invalidResponse() }
}

function text(value, nullable = false) {
  if (typeof value === 'string' || (nullable && value === null)) return value
  throw invalidResponse()
}

function availability(value) {
  if (value === null || value === 'AVAILABLE' || value === 'UNAVAILABLE') return value
  throw invalidResponse()
}

function readBuyerProfile(value) {
  return { supplierId: uuid(value?.supplierId), companyName: text(value.companyName) }
}

function readOwnProfile(value) {
  const parsed = readBuyerProfile(value)
  if (value.status !== 'ACTIVE' && value.status !== 'INACTIVE') throw invalidResponse()
  return { ...parsed, status: value.status }
}

function readOwnListing(value) {
  return {
    supplierMaterialId: uuid(value?.supplierMaterialId),
    materialId: uuid(value.materialId),
    supplierProductCode: text(value.supplierProductCode, true),
    availabilityStatus: availability(value.availabilityStatus),
    productDescription: text(value.productDescription, true),
  }
}

function readBuyerListing(value) {
  return {
    materialId: uuid(value?.materialId),
    materialCategoryId: uuid(value.materialCategoryId),
    materialCategoryName: text(value.materialCategoryName),
    name: text(value.name),
    defaultUnit: text(value.defaultUnit),
    availabilityStatus: availability(value.availabilityStatus),
  }
}

function readPage(value, parser) {
  const { number, size, totalItems, totalPages } = value?.page ?? {}
  if (!Array.isArray(value?.data) || ![number, size, totalItems, totalPages].every(Number.isSafeInteger)
    || number < 1 || number > 10000 || size < 1 || size > 100 || totalItems < 0 || totalPages < 0
    || value.data.length > size) throw invalidResponse()
  return { data: value.data.map(parser), page: { number, size, totalItems, totalPages } }
}

function revisionFor(path, revision) {
  if (revision?.path !== path || !etagPattern.test(revision.etag)) {
    throw new SupplierValidationError('revision', 'Reload this resource before saving.')
  }
  return revision.etag
}

export function createSupplierApi(request) {
  async function call(path, parse, options = {}, versionedPath) {
    const { data, etag } = await request(path, { ...options, problemFields })
    options.signal?.throwIfAborted()
    const resource = parse(data)
    if (!versionedPath) return resource
    if (typeof etag !== 'string' || !etagPattern.test(etag)) throw invalidResponse()
    return { resource, revision: Object.freeze({ path: versionedPath(resource), etag }) }
  }

  const profilePath = () => profile
  const listingPath = listing => `${listings}/${listing.supplierMaterialId}`
  const page = (path, filter, parser, signal) => call(`${path}?${supplierQuery(filter)}`, data => readPage(data, parser), { signal })
  const buyerPath = id => `${root}/${supplierId(id, 'supplierId')}`
  return {
    ownProfile: signal => call(profile, readOwnProfile, { signal }, profilePath),
    createProfile: (name, signal) => call(profile, readOwnProfile,
      { method: 'POST', body: { companyName: normalizeName(name) }, signal }, profilePath),
    renameProfile: (name, revision, signal) => call(profile, readOwnProfile,
      { method: 'PATCH', body: { companyName: normalizeName(name) }, ifMatch: revisionFor(profile, revision), signal }, profilePath),
    setActive: (active, revision, signal) => call(profile + (active ? '/activate' : '/deactivate'), readOwnProfile,
      { method: 'POST', body: { expectedSupplierRevision: revisionFor(profile, revision).slice(1, -1) }, signal }, profilePath),
    ownListings: (filter, signal) => page(listings, filter, readOwnListing, signal),
    ownListing: (id, signal) => {
      const path = `${listings}/${supplierId(id, 'supplierMaterialId')}`
      return call(path, data => {
        const result = readOwnListing(data)
        if (listingPath(result) !== path) throw invalidResponse()
        return result
      }, { signal }, listingPath)
    },
    createListing: (materialId, draft, signal) => call(listings, readOwnListing, {
      method: 'POST', body: { materialId: supplierId(materialId, 'materialId'), ...listingChanges(draft) }, signal,
    }, listingPath),
    editListing: (id, changes, revision, signal) => {
      const path = `${listings}/${supplierId(id, 'supplierMaterialId')}`
      const body = listingChanges(changes)
      if (!Object.keys(body).length) throw new SupplierValidationError('listing', 'Change at least one field before saving.')
      return call(path, data => {
        const result = readOwnListing(data)
        if (listingPath(result) !== path) throw invalidResponse()
        return result
      }, { method: 'PATCH', body, ifMatch: revisionFor(path, revision), signal }, listingPath)
    },
    directory: (filter, signal) => page(root, filter, readBuyerProfile, signal),
    buyerProfile: (id, signal) => {
      const path = buyerPath(id)
      return call(path, data => {
        const result = readBuyerProfile(data)
        if (buyerPath(result.supplierId) !== path) throw invalidResponse()
        return result
      }, { signal })
    },
    buyerListings: (id, filter, signal) => page(buyerPath(id) + '/materials', filter, readBuyerListing, signal),
  }
}

const safeMessages = {
  SUPPLIER_PROFILE_EXISTS: 'A profile already exists for your organization.',
  SUPPLIER_MATERIAL_EXISTS: 'This material already has a listing.',
  SUPPLIER_SKU_EXISTS: 'That supplier SKU is already in use.',
  SUPPLIER_INACTIVE: 'Your supplier profile is inactive. Activate it to change listings.',
  SUPPLIER_VERSION_CONFLICT: 'This record changed. Review the refreshed values before saving again.',
  SUPPLIER_PRECONDITION_REQUIRED: 'Reload the record to obtain its current revision.',
  AUTH_CSRF_INVALID: 'The security check expired. Submit again when ready.',
  INVALID_RESPONSE: 'The supplier service returned an invalid response.',
}
export function supplierMessage(error) {
  if (error instanceof SupplierValidationError) return error.message
  if (Object.hasOwn(safeMessages, error?.code ?? '')) return safeMessages[error.code]
  if (error?.status === 403) return 'Your account cannot access this supplier workspace or operation.'
  if (error?.status === 404) return 'This supplier resource is no longer available.'
  if (error?.status === 422) return 'Check the highlighted values and try again.'
  if (error?.status === 401) return 'Sign in again to continue.'
  if (error?.status >= 400 && error?.status < 500) return 'The supplier request could not be accepted.'
  return 'The supplier service is temporarily unavailable. Try again.'
}

export function refreshAfterWrite(error) {
  return Boolean(error && !(error instanceof SupplierValidationError) && (
    error.status === 0 || error.status >= 500 || error.status === 412 || error.status === 428
    || ['INVALID_RESPONSE', 'SUPPLIER_VERSION_CONFLICT', 'SUPPLIER_PROFILE_EXISTS', 'SUPPLIER_INACTIVE'].includes(error.code)
  ))
}
