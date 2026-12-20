import { accountStatuses, businessRoles, organizationTypes, platformRole } from './adminModel.js'

// Client for the System Administrator API (/api/v1/admin). The server is the sole authority: it checks the active
// session, the System Administrator role and the organization-less platform account on every request, and enforces
// role eligibility, platform-account protection and If-Match revisions on mutations. `isPlatformAdministrator` only
// chooses which interface to render; it grants nothing. No credential is ever sent or received by this client.

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const organizationStatuses = ['ACTIVE', 'INACTIVE']
const allRoles = [platformRole, ...businessRoles]
export const adminPageSizes = { users: 25, organizations: 12, filterOptions: 100 }

export const isPlatformAdministrator = user => Boolean(user && user.organizationId === null && Array.isArray(user.roles) && user.roles.includes(platformRole))


function invalid() { return Object.assign(new Error('The administration response could not be verified.'), { status: 503 }) }
const count = value => { if (!Number.isSafeInteger(value) || value < 0) throw invalid(); return value }
const text = value => { if (typeof value !== 'string') throw invalid(); return value }
const id = value => { if (typeof value !== 'string' || !uuid.test(value)) throw invalid(); return value.toLowerCase() }
const oneOf = (value, values) => { if (!values.includes(value)) throw invalid(); return value }
const instant = value => { if (typeof value !== 'string' || !Number.isFinite(Date.parse(value))) throw invalid(); return value }
const counts = (value, keys) => {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw invalid()
  return Object.fromEntries(keys.map(key => [key, Object.hasOwn(value, key) ? count(value[key]) : 0]))
}
const roles = value => { if (!Array.isArray(value)) throw invalid(); return value.map(role => oneOf(role, allRoles)) }
const page = value => {
  if (!value || typeof value !== 'object') throw invalid()
  return { number: count(value.number), size: count(value.size), totalItems: count(value.totalItems), totalPages: count(value.totalPages) }
}
const list = value => { if (!Array.isArray(value)) throw invalid(); return value }

const reference = value => value === null ? null
  : { organizationId: id(value?.organizationId), name: text(value.name), type: oneOf(value.type, organizationTypes), status: oneOf(value.status, organizationStatuses) }
export const parseUser = value => ({ userId: id(value?.userId), fullName: text(value.fullName), email: text(value.email),
  organization: reference(value.organization ?? null), roles: roles(value.roles), status: oneOf(value.status, accountStatuses), createdAt: instant(value.createdAt) })
const organization = value => ({ organizationId: id(value?.organizationId), name: text(value.name), type: oneOf(value.type, organizationTypes),
  status: oneOf(value.status, organizationStatuses), createdAt: instant(value.createdAt), memberCount: count(value.memberCount), activeMemberCount: count(value.activeMemberCount) })
const member = value => ({ userId: id(value?.userId), fullName: text(value.fullName), email: text(value.email), roles: roles(value.roles), status: oneOf(value.status, accountStatuses) })

export function parseDashboard(value) {
  if (!value || typeof value !== 'object') throw invalid()
  return {
    totalAccounts: count(value.totalAccounts), accountStatuses: counts(value.accountStatuses, accountStatuses),
    totalOrganizations: count(value.totalOrganizations), organizationStatuses: counts(value.organizationStatuses, organizationStatuses),
    organizationTypes: counts(value.organizationTypes, organizationTypes), roleAssignments: counts(value.roleAssignments, allRoles),
    activeAdministrators: count(value.activeAdministrators),
  }
}
export const parseUserPage = value => ({ data: list(value?.data).map(parseUser), page: page(value.page) })
export const parseOrganizationPage = value => ({ data: list(value?.data).map(organization), page: page(value.page) })
export const parseOrganizationDetail = value => ({ organization: organization(value?.organization), members: list(value.members).map(member), roleAssignments: counts(value.roleAssignments, allRoles) })

/** Query string for the directory endpoints; 'ALL' and empty values are omitted, so the server applies no filter. */
export function adminQuery(query) {
  const params = new URLSearchParams()
  for (const key of ['page', 'pageSize', 'search', 'organizationId', 'role', 'status', 'type']) {
    const value = typeof query[key] === 'string' ? query[key].trim() : query[key]
    if (value === undefined || value === null || value === '' || value === 'ALL') continue
    params.set(key, String(value))
  }
  const serialized = params.toString()
  return serialized ? `?${serialized}` : ''
}

const messages = { 401: 'Your session has ended. Sign in again.', 403: 'This administrative view is unavailable to your account.',
  404: 'No record matches this identifier.', 503: 'The administration service is temporarily unavailable. Try again.' }

// Mutation outcomes by server code. Unknown codes fall back to the status message; server text is never shown.
const mutationMessages = {
  ADMIN_VERSION_CONFLICT: 'This record was changed elsewhere. Reload it and review the change before trying again.',
  ADMIN_PLATFORM_ACCOUNT_PROTECTED: 'Platform administrator accounts are managed only with the operator bootstrap tool.',
  ADMIN_NO_CHANGE: 'Nothing changed: the record already has this value.',
  ADMIN_ACCOUNT_NOT_ACTIVE: 'Only active accounts can have their roles changed.',
  ADMIN_ROLE_NOT_ELIGIBLE: 'These roles are not eligible for this organization type.',
  ADMIN_ORGANIZATION_HAS_UNFULFILLED_ORDERS: 'This supplier organization cannot be deactivated while it has unfulfilled purchase orders.',
  ADMIN_ORGANIZATION_INACTIVE: 'The organization is inactive. Activate the organization first.',
  ADMIN_DUPLICATE_ORGANIZATION_NAME: 'An organization with this name already exists.',
  ADMIN_VALIDATION_FAILED: 'Check the highlighted value and try again.',
  ADMIN_ROLE_CATALOG_INCOMPLETE: 'The role catalog is incomplete. Ask the platform operator to initialize the roles.',
  AUTH_CSRF_INVALID: 'Your security token expired. Try again.',
}
const mutationStatus = { 400: 'The request could not be accepted. Reload the record and try again.', 409: 'The change conflicts with the current record.',
  412: mutationMessages.ADMIN_VERSION_CONFLICT, 422: mutationMessages.ADMIN_VALIDATION_FAILED, 428: mutationMessages.ADMIN_VERSION_CONFLICT }
const fields = ['roles', 'status', 'name', 'type']

const system = value => {
  if (!value || typeof value !== 'object') throw invalid()
  const optional = item => item === null ? null : text(item)
  return { apiStatus: oneOf(value.apiStatus, ['AVAILABLE']), applicationVersion: text(value.applicationVersion), environment: text(value.environment),
    databaseStatus: oneOf(value.databaseStatus, ['AVAILABLE']), databaseMajorVersion: count(value.databaseMajorVersion), schemaVersion: optional(value.schemaVersion ?? null),
    pendingMigrations: count(value.pendingMigrations), auditTrail: oneOf(value.auditTrail, ['RECENT_EVENTS']), checkedAt: instant(value.checkedAt) }
}

export function createAdminApi(request) {
  async function get(path, signal, parse) {
    let data
    try { ({ data } = await request(path, { signal })) } catch (error) {
      if (error.name === 'AbortError') throw error
      throw Object.assign(new Error(messages[error.status] ?? 'The administration data could not be loaded. Try again.'), { status: error.status })
    }
    return parse(data)
  }
  // Detail reads keep the ETag so a later mutation can be conditional on exactly what the administrator reviewed.
  async function versioned(path, signal, parse) {
    let result
    try { result = await request(path, { signal }) } catch (error) {
      if (error.name === 'AbortError') throw error
      throw Object.assign(new Error(messages[error.status] ?? 'The administration data could not be loaded. Try again.'), { status: error.status })
    }
    return { ...parse(result.data), revision: typeof result.etag === 'string' ? result.etag : null }
  }
  async function mutate(path, method, body, revision, parse) {
    let result
    try {
      result = await request(path, { method, body, ...(revision ? { ifMatch: revision } : {}), problemFields: fields })
    } catch (error) {
      if (error.name === 'AbortError') throw error
      throw Object.assign(new Error(mutationMessages[error.code] ?? messages[error.status] ?? mutationStatus[error.status] ?? 'The change could not be saved. Try again.'),
        { status: error.status, code: error.code, fields: error.fields ?? [] })
    }
    return { ...parse(result.data), revision: typeof result.etag === 'string' ? result.etag : null }
  }
  return {
    dashboard: signal => get('/admin/dashboard', signal, parseDashboard),
    users: (query, signal) => get('/admin/users' + adminQuery(query), signal, parseUserPage),
    user: (userId, signal) => versioned(`/admin/users/${id(userId)}`, signal, parseUser),
    organizations: (query, signal) => get('/admin/organizations' + adminQuery(query), signal, parseOrganizationPage),
    organization: (organizationId, signal) => versioned(`/admin/organizations/${id(organizationId)}`, signal, parseOrganizationDetail),
    system: signal => get('/admin/system', signal, system),
    events: signal => get('/admin/system/events', signal, data => list(data).map(event => ({
      timestamp: instant(event?.timestamp), operation: oneOf(event.operation, ['UserRoles', 'UserStatus', 'OrganizationCreated', 'OrganizationStatus']),
      outcome: oneOf(event.outcome, ['Committed', 'Rejected', 'Unavailable']),
    }))),
    settings: signal => get('/admin/settings', signal, data => ({
      idleTimeoutSeconds: count(data?.idleTimeoutSeconds), absoluteLifetimeSeconds: count(data?.absoluteLifetimeSeconds),
    })),
    setUserRoles: (userId, revision, roles) => mutate(`/admin/users/${id(userId)}/roles`, 'PUT', { roles: roles.map(role => oneOf(role, businessRoles)) }, revision, parseUser),
    setUserStatus: (userId, revision, status) => mutate(`/admin/users/${id(userId)}/status`, 'PUT', { status: oneOf(status, accountStatuses) }, revision, parseUser),
    createOrganization: (name, type) => mutate('/admin/organizations', 'POST', { name, type: oneOf(type, organizationTypes) }, null, organization),
    setOrganizationStatus: (organizationId, revision, status) =>
      mutate(`/admin/organizations/${id(organizationId)}/status`, 'PUT', { status: oneOf(status, organizationStatuses) }, revision, organization),
  }
}
