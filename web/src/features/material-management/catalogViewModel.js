import { CatalogApiError } from './catalogApi.js'

const catalogRoles = new Set(['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER'])

export function canBrowseCatalog(roles) {
  return Array.isArray(roles) && roles.some(role => catalogRoles.has(role))
}

export function catalogErrorState(error) {
  if (error instanceof CatalogApiError && error.status === 401) {
    return { kind: 'session', title: 'Your session has ended', message: 'Sign in again to continue browsing the catalog.' }
  }
  if (error instanceof CatalogApiError && error.status === 403) {
    return { kind: 'denied', title: 'Catalog access denied', message: 'Your account does not have permission to browse the shared material catalog.' }
  }
  if (error instanceof CatalogApiError && error.code === 'INVALID_RESPONSE') {
    return { kind: 'invalid', title: 'Catalog data could not be displayed', message: 'The catalog service returned data in an unexpected format. Try again later.' }
  }
  if (error instanceof CatalogApiError && (error.status === 503 || error.code === 'NETWORK_ERROR' || error.code === 'TIMEOUT')) {
    return { kind: 'unavailable', title: 'Catalog temporarily unavailable', message: 'We could not load the shared catalog. Check your connection and try again.' }
  }
  return { kind: 'error', title: 'Catalog request failed', message: 'The requested catalog information could not be loaded. Try again.' }
}

export function pageRange(page) {
  const totalPages = Math.max(1, page.totalPages)
  return { current: Math.min(page.number, totalPages), total: totalPages }
}
