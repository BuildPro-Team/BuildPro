import { localDateFormat } from '../../i18n/i18n.js'
export const projectIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const boundary = '[\\u0009-\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000-\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000]'
const trim = new RegExp(`^${boundary}+|${boundary}+$`, 'gu')
export const trimProjectText = value => value.replace(trim, '')
export const wellFormed = value => [...value].every(character => { const scalar = character.codePointAt(0); return scalar < 0xd800 || scalar > 0xdfff })
export function projectNameError(value) {
  const normalized = trimProjectText(value)
  if (!wellFormed(normalized) || [...normalized].some(character => { const scalar = character.codePointAt(0); return scalar <= 0x1f || scalar >= 0x7f && scalar <= 0x9f })) return 'Use valid text without control characters.'
  if ([...normalized].length < 1 || [...normalized].length > 200) return 'Enter a Project name of 1–200 characters.'
  return null
}
export function searchError(value) {
  const normalized = trimProjectText(value)
  return !wellFormed(normalized) || normalized.includes('\0') || [...normalized].length > 200 ? 'Search must contain valid text of up to 200 characters.' : null
}
export function canReadProjects(user) { return Boolean(user?.organizationId && user.roles.some(role => ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].includes(role))) }
export function canManageProjects(user) { return Boolean(user?.organizationId && user.roles.includes('MANAGER')) }
export const roleLabel = role => ({ MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer' })[role] ?? 'Buyer role'
export const displayDate = value => localDateFormat({ dateStyle: 'medium' }).format(new Date(value))
export function strongEtag(value, prefix) { return typeof value === 'string' && new RegExp(`^"${prefix}\\.[A-Za-z0-9_-]{43}"$`).test(value) }
