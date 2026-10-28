import {
  normalizeCategoryCreate,
  normalizeCategoryPatch,
  normalizeMaterialCreate,
  normalizeMaterialPatch,
} from './catalogValidation.js'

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
