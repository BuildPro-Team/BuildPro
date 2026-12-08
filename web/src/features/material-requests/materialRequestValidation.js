import { projectIdPattern, trimProjectText, wellFormed } from '../project-management/projectValidation.js'
import { localDateFormat } from '../../i18n/i18n.js'

// Mirrors the server grammar exactly (contract §11, PROPOSED): no exponent, sign, separators or rounding.
export const quantityPattern = /^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$/
export const datePattern = /^\d{4}-\d{2}-\d{2}$/
export const specificationLimit = 2000
export const statuses = ['DRAFT', 'PENDING_APPROVAL', 'MODIFICATION_REQUESTED', 'APPROVED', 'REJECTED']
export const editableStatuses = ['DRAFT', 'MODIFICATION_REQUESTED']
export const requestIdPattern = projectIdPattern

export function quantityError(value) {
  if (typeof value !== 'string' || !quantityPattern.test(value) || !/[1-9]/.test(value)) return 'Enter a quantity greater than 0 with up to 15 whole digits and 3 decimal places, for example 12.5.'
  return null
}

export function normalizeSpecification(value) {
  const normalized = trimProjectText(value ?? '')
  return normalized.length ? normalized : null
}
export function specificationError(value) {
  const normalized = normalizeSpecification(value)
  if (normalized === null) return null
  if (!wellFormed(normalized) || normalized.includes('\0')) return 'Use valid text without null characters.'
  if ([...normalized].length > specificationLimit) return `Use up to ${specificationLimit} characters.`
  return null
}

export function requiredDateError(value) {
  if (value === null || value === '') return null
  if (typeof value !== 'string' || !datePattern.test(value)) return 'Enter a date as YYYY-MM-DD.'
  const [year, month, day] = value.split('-').map(Number)
  const parsed = new Date(Date.UTC(year, month - 1, day))
  return year >= 1 && parsed.getUTCFullYear() === year && parsed.getUTCMonth() === month - 1 && parsed.getUTCDate() === day ? null : 'Enter a real calendar date.'
}

// UI predicates only; the server re-checks membership, ownership and Project state on every write.
export const canReadMaterialRequests = user => Boolean(user?.organizationId && user.roles.some(role => ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].includes(role)))
export const canReviewMaterialRequests = user => Boolean(user?.organizationId && user.roles.includes('MANAGER'))
export const canCreateMaterialRequests = user => Boolean(user?.organizationId && user.roles.includes('SITE_ENGINEER') && !canReviewMaterialRequests(user))
export const canEditMaterialRequest = (user, request) => canCreateMaterialRequests(user) && request.requestedByUserId === user.id?.toLowerCase() && editableStatuses.includes(request.status)

export const statusLabel = status => ({ DRAFT: 'Draft', PENDING_APPROVAL: 'Pending approval', MODIFICATION_REQUESTED: 'Modification requested', APPROVED: 'Approved', REJECTED: 'Rejected' })[status] ?? 'Unknown'
export const displayRequiredDate = value => value
  ? localDateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(value + 'T00:00:00Z'))
  : 'Not set'

export function decisionCommentError(value, action) {
  const invalid = specificationError(value)
  if (invalid) return invalid
  if (action !== 'approve' && normalizeSpecification(value) === null) return 'Enter a reason for this decision.'
  return null
}
