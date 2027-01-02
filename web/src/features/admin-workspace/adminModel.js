// Pure presentation helpers for the System Administrator workspace. They reshape data returned by the read-only Admin
// API (or, in the local design preview, synthetic fixtures); they never authorize anything. The server enforces access.

export const accountStatuses = ['ACTIVE', 'INACTIVE', 'SUSPENDED']
export const businessRoles = ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
export const platformRole = 'SYSTEM_ADMINISTRATOR'
export const organizationTypes = ['CONSTRUCTION_COMPANY', 'SUPPLIER']

/** Percentage rounded to a whole number, or null when the denominator is zero or the data is incomplete. */
export function percent(part, total) {
  if (!Number.isFinite(part) || !Number.isFinite(total) || total <= 0 || part < 0) return null
  return Math.round((part / total) * 100)
}

export function countBy(rows, key, keys) {
  const counts = Object.fromEntries(keys.map(value => [value, 0]))
  for (const row of rows) if (Object.hasOwn(counts, row[key])) counts[row[key]] += 1
  return counts
}

/** Role assignment counts; people with several roles count once per role (assignments overlap). */
export function roleAssignments(users) {
  const counts = Object.fromEntries([platformRole, ...businessRoles].map(role => [role, 0]))
  for (const user of users) for (const role of user.roles) if (Object.hasOwn(counts, role)) counts[role] += 1
  return counts
}

/** Eligible roles by account type: platform accounts hold System Administrator only; tenants hold their type's roles. */
export function eligibleRoles(organization) {
  if (!organization) return [platformRole]
  return organization.type === 'SUPPLIER' ? ['SUPPLIER'] : ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER']
}

export function filterUsers(users, { status = 'ALL', search = '', organizationId = 'ALL', role = 'ALL' } = {}) {
  const needle = search.trim().toLocaleLowerCase()
  return users.filter(user => (status === 'ALL' || user.status === status)
    && (organizationId === 'ALL' || (organizationId === 'PLATFORM' ? !user.organizationId : user.organizationId === organizationId))
    && (role === 'ALL' || user.roles.includes(role))
    && (!needle || user.fullName.toLocaleLowerCase().includes(needle) || user.email.toLocaleLowerCase().includes(needle)))
}

export function paginate(rows, page, size) {
  const totalPages = Math.max(1, Math.ceil(rows.length / size))
  const number = Math.min(Math.max(1, page), totalPages)
  const start = (number - 1) * size
  return { rows: rows.slice(start, start + size), number, totalPages, from: rows.length ? start + 1 : 0, to: Math.min(start + size, rows.length), total: rows.length }
}

/** Exact lookup; an unknown identifier yields null (never a fallback to another record). */
export const findById = (rows, key, id) => rows.find(row => row[key] === id) ?? null

/**
 * Proposed safeguards for lifecycle changes, shown as requirements for a future server implementation.
 * The browser can explain them but never enforces them.
 */
export function lifecycleSafeguards(user, activeAdministrators, viewerId) {
  return {
    self: user.userId === viewerId,
    lastActiveAdmin: user.status === 'ACTIVE' && user.roles.includes(platformRole) && Number.isSafeInteger(activeAdministrators) && activeAdministrators <= 1,
  }
}

export const logSeverities = ['INFO', 'WARN', 'ERROR']
export const filterLogs = (events, severity) => severity === 'ALL' ? events : events.filter(event => event.severity === severity)

/** Defensive redaction for anything rendered as an event message: secrets never reach the screen. */
export function redact(text) {
  return String(text ?? '')
    .replace(/\b(Bearer|Basic)\s+[A-Za-z0-9._~+/-]+=*/giu, '$1 [redacted]')
    .replace(/(password|passwd|pwd|secret|token|api[_-]?key|authorization)\s*[:=]\s*(?:(?:Bearer|Basic) \[redacted\]|\S+)/giu, '$1=[redacted]')
    .replace(/(Host|Server|Data Source|User ID|Username|Password)=[^;]+;?/giu, '[connection redacted]')
}

// Display labels (translated at render).
export const roleNames = { SYSTEM_ADMINISTRATOR: 'System Administrator', MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier' }
export const statusNames = { ACTIVE: 'Active', INACTIVE: 'Inactive', SUSPENDED: 'Suspended' }
export const typeNames = { CONSTRUCTION_COMPANY: 'Construction company', SUPPLIER: 'Supplier organization' }

// Distinct illustrative imagery per organization type, chosen stably from the organization identifier.
const constructionCovers = [{ set: 'arch', name: 'skylineTower' }, { set: 'arch', name: 'metroHub' }, { set: 'arch', name: 'harborBridge' }, { set: 'arch', name: 'loginTower' }]
const supplierCovers = [{ set: 'photo', name: 'roleProcurement' }, { set: 'photo', name: 'roleSupplier' }, { set: 'arch', name: 'logisticsCampus' }]
export function organizationCover(organization) {
  const pool = organization?.type === 'SUPPLIER' ? supplierCovers : constructionCovers
  let hash = 0
  for (const character of String(organization?.organizationId ?? '')) hash = (hash * 31 + character.codePointAt(0)) >>> 0
  return pool[hash % pool.length]
}
