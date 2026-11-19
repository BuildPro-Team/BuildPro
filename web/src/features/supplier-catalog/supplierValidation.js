import { trimCatalogBoundary, validateCategoryId } from '../material-management/catalogValidation.js'

export const supplierRoot = '/supplier-catalog'
export const supplierManage = supplierRoot + '/manage'
export const availabilityLabels = { AVAILABLE: 'Available', UNAVAILABLE: 'Unavailable', UNSPECIFIED: 'Unspecified' }

export function supplierAffordances(user) {
  // The session exposes roles and organization ID. The API verifies organization type and scope.
  return {
    manage: Boolean(user.organizationId && user.roles.includes('SUPPLIER')),
    discover: Boolean(user.organizationId && user.roles.includes('PROCUREMENT_OFFICER')),
  }
}

export class SupplierValidationError extends Error {
  constructor(field, message) {
    super(message)
    this.fieldErrors = { [field]: message }
  }
}

export function supplierId(value, field) {
  try { return validateCategoryId(value, field) } catch {
    throw new SupplierValidationError(field, 'Choose a valid item.')
  }
}

function normalizeText(value, field, limit, { required = false, description = false } = {}) {
  if (value === null && !required) return null
  let normalized
  try { normalized = trimCatalogBoundary(value) } catch {
    throw new SupplierValidationError(field, 'Enter valid Unicode text.')
  }
  for (const scalar of value) {
    const code = scalar.codePointAt(0)
    if ((code <= 0x1F || (code >= 0x7F && code <= 0x9F)) && !(description && (code === 9 || code === 10))) {
      throw new SupplierValidationError(field, 'Control characters are not allowed in this field.')
    }
  }
  if (required && !normalized) throw new SupplierValidationError(field, 'This field is required.')
  if ([...normalized].length > limit) throw new SupplierValidationError(field, `Use at most ${limit} characters.`)
  return normalized || null
}

export function normalizeName(value) {
  return normalizeText(value, 'companyName', 200, { required: true })
}

function normalizeAvailability(value) {
  if (value === null || value === 'AVAILABLE' || value === 'UNAVAILABLE') return value
  throw new SupplierValidationError('availabilityStatus', 'Choose an availability option.')
}

const listingFields = {
  supplierProductCode: value => normalizeText(value, 'supplierProductCode', 64),
  availabilityStatus: normalizeAvailability,
  productDescription: value => normalizeText(value, 'productDescription', 2000, { description: true }),
}

export function listingChanges(draft, current) {
  return Object.fromEntries(Object.entries(listingFields)
    .filter(([key]) => Object.hasOwn(draft, key))
    .map(([key, normalize]) => [key, normalize(draft[key])])
    .filter(([key, value]) => !current || current[key] !== value))
}

export function supplierQuery(query = {}) {
  const { search, materialId, materialCategoryId, availabilityStatus, page = 1, pageSize = 25 } = query
  const params = new URLSearchParams()
  for (const [field, value, limit] of [['page', page, 10000], ['pageSize', pageSize, 100]]) {
    if (!Number.isInteger(value) || value < 1 || value > limit) {
      throw new SupplierValidationError(field, `Use a whole number from 1 to ${limit}.`)
    }
    params.set(field, String(value))
  }
  const keyword = normalizeText(search ?? '', 'search', 200)
  if (keyword) params.set('search', keyword)
  if (materialId) params.set('materialId', supplierId(materialId, 'materialId'))
  if (materialCategoryId) params.set('materialCategoryId', supplierId(materialCategoryId, 'materialCategoryId'))
  if (availabilityStatus) {
    if (!Object.hasOwn(availabilityLabels, availabilityStatus)) {
      throw new SupplierValidationError('availabilityStatus', 'Choose a supported filter.')
    }
    params.set('availabilityStatus', availabilityStatus)
  }
  return params.toString()
}

export function availabilityLabel(value) {
  return availabilityLabels[value ?? 'UNSPECIFIED']
}

export function hasFieldError(error, field) {
  return Boolean(error?.fieldErrors?.[field] || error?.fields?.includes(field))
}
