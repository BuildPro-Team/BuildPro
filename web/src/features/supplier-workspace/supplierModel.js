// Small helpers shared by the Supplier architectural screens (no React; safe for unit tests).
import { supplierMessage } from '../supplier-catalog/supplierApi.js'

export { supplierListingsPath } from '../procurement-workspace/experienceRoutes.js'

/** The organization's own supplier profile, or null when none has been initialized yet (404). */
export async function ownProfileOrAbsent(api, signal) {
  try { return await api.ownProfile(signal) } catch (error) {
    if (error.status === 404) return null
    throw error
  }
}

/** Supplier API errors expressed in the { message, status } shape the shared Failure and Notice components show. */
export const supplierFailure = error => error ? Object.assign(new Error(supplierMessage(error)), { status: error.status, code: error.code }) : null

/** Resolves catalog names and categories for listings that only carry materialId (unavailable names stay explicit). */
export async function withMaterialNames(catalog, rows, signal, onSessionExpired) {
  return Promise.all(rows.map(async row => {
    try {
      const { resource } = await catalog.getMaterial(row.materialId, signal)
      return { ...row, name: resource.name, categoryName: resource.materialCategoryName, unit: resource.defaultUnit }
    } catch (error) {
      if (signal?.aborted) throw error
      if (error.status === 401) { onSessionExpired?.(); throw error }
      return { ...row, name: null, categoryName: null, unit: null }
    }
  }))
}
