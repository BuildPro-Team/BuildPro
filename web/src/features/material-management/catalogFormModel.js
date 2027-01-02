import {
  normalizeCategoryCreate,
  normalizeCategoryPatch,
  normalizeMaterialCreate,
  normalizeMaterialPatch,
} from './catalogValidation.js'
import { CatalogApiError } from './catalogApi.js'

export function categoryDraft(resource = {}) {
  return { name: resource.name ?? '' }
}

export function materialDraft(resource = {}) {
  return {
    materialCategoryId: resource.materialCategoryId ?? '',
    name: resource.name ?? '',
    defaultUnit: resource.defaultUnit ?? '',
    specification: resource.specification ?? '',
  }
}

export function categoryCreatePayload(draft) {
  return normalizeCategoryCreate(draft)
}

export function materialCreatePayload(draft) {
  return normalizeMaterialCreate(draft)
}

export function categoryPatchPayload(draft, current) {
  const normalized = normalizeCategoryCreate(draft)
  const patch = normalized.name === current.name ? {} : { name: draft.name }
  return normalizeCategoryPatch(patch, current)
}

export function materialPatchPayload(draft, current) {
  const normalized = normalizeMaterialCreate(draft)
  const patch = {}
  if (normalized.materialCategoryId !== current.materialCategoryId) patch.materialCategoryId = draft.materialCategoryId
  if (normalized.name !== current.name) patch.name = draft.name
  if (normalized.defaultUnit !== current.defaultUnit) patch.defaultUnit = draft.defaultUnit
  if (normalized.specification !== current.specification) patch.specification = normalized.specification
  return normalizeMaterialPatch(patch, current)
}

/** Safe, user-facing description of a failed catalog write (no server detail is exposed). */
export function catalogWriteError(error) {
  if (error instanceof CatalogApiError) {
    if (error.status === 401) return { kind: 'session', message: 'Your session has ended. Sign in again to continue.', fields: {} }
    if (error.status === 403) return { kind: 'denied', message: 'Your account is not authorized to manage the shared catalog.', fields: {} }
    if (error.status === 404) return { kind: 'missing', message: 'This catalog record no longer exists. Your unsaved input has been kept for review.', fields: {} }
    if (error.status === 409 && (error.code === 'MATERIAL_REFERENCED_IMMUTABLE' || error.code === 'MATERIAL_CATEGORY_REFERENCED_IMMUTABLE')) return { kind: 'referenced', message: 'This catalog record is already used by procurement records, so its details can no longer be changed.', fields: {} }
    if (error.status === 409) return { kind: 'conflict', message: 'A catalog record with these values already exists, or the change conflicts with current data.', fields: error.fieldErrors }
    if (error.status === 412) return { kind: 'stale', message: 'This record changed after you opened it. Refresh the current version before deciding whether to submit again.', fields: {} }
    if (error.status === 413) return { kind: 'too-large', message: 'The catalog change is too large to send. Reduce the entered content and try again.', fields: {} }
    if (error.status === 415) return { kind: 'unsupported', message: 'The catalog change could not be sent in a supported format. Your input has been kept.', fields: {} }
    if (error.status === 422) return { kind: 'validation', message: 'Review the highlighted catalog values.', fields: error.fieldErrors }
    if (error.status === 400) return { kind: 'invalid', message: 'The catalog request could not be accepted. Review your input before trying again.', fields: error.fieldErrors }
    if (error.status === 428) return { kind: 'stale', message: 'The current record revision is required. Refresh it before submitting again.', fields: {} }
    if (error.status === 503) return { kind: 'unavailable', message: 'The catalog service is temporarily unavailable. Your input has been kept.', fields: {} }
    if (error.code === 'NETWORK_ERROR' || error.code === 'TIMEOUT') return { kind: 'uncertain', message: 'The request outcome could not be confirmed. Your input has been kept; refresh the current record before deciding whether to try again.', fields: {} }
  }
  return { kind: 'error', message: 'The catalog change could not be saved. Your input has been kept.', fields: {} }
}
