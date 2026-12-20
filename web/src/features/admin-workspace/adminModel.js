// Admin workspace presentation helpers.

export const accountStatuses = ['ACTIVE', 'INACTIVE', 'SUSPENDED']
export const businessRoles = ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
export const platformRole = 'SYSTEM_ADMINISTRATOR'
export const organizationTypes = ['CONSTRUCTION_COMPANY', 'SUPPLIER']

/** Percentage rounded to a whole number, or null when the denominator is zero or the data is incomplete. */
export function percent(part, total) {
  if (!Number.isFinite(part) || !Number.isFinite(total) || total <= 0 || part < 0) return null
  return Math.round((part / total) * 100)
}

/** Eligible roles by account type: platform accounts hold System Administrator only; tenants hold their type's roles. */
export function eligibleRoles(organization) {
  if (!organization) return [platformRole]
  return organization.type === 'SUPPLIER' ? ['SUPPLIER'] : ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER']
}

/**
 * Presentation for server-enforced lifecycle restrictions.
 */
export function lifecycleSafeguards(user, activeAdministrators, viewerId) {
  return {
    self: user.userId === viewerId,
    lastActiveAdmin: user.status === 'ACTIVE' && user.roles.includes(platformRole) && Number.isSafeInteger(activeAdministrators) && activeAdministrators <= 1,
  }
}

// Display labels (translated at render).
export const roleNames = { SYSTEM_ADMINISTRATOR: 'System Administrator', MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier' }
export const statusNames = { ACTIVE: 'Active', INACTIVE: 'Inactive', SUSPENDED: 'Suspended' }
export const typeNames = { CONSTRUCTION_COMPANY: 'Construction company', SUPPLIER: 'Supplier organization' }

// Distinct illustrative imagery per organization type, chosen stably from the organization identifier.
const constructionCovers = [{ set: 'photo', name: 'roleManager' }, { set: 'photo', name: 'roleSiteEngineer' }]
const supplierCovers = [{ set: 'photo', name: 'roleProcurement' }, { set: 'photo', name: 'roleSupplier' }]
export function organizationCover(organization) {
  const pool = organization?.type === 'SUPPLIER' ? supplierCovers : constructionCovers
  let hash = 0
  for (const character of String(organization?.organizationId ?? '')) hash = (hash * 31 + character.codePointAt(0)) >>> 0
  return pool[hash % pool.length]
}
