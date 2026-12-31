// Dev-only data source for the local Admin design preview. It serves SYNTHETIC fixtures in the exact shapes returned by
// the read-only Admin API (/api/v1/admin), applying the same filter and pagination semantics in memory. It makes no
// network request and is imported only by the preview entry, never by the production application.
import { accountStatuses, businessRoles, organizationTypes, platformRole } from '../features/admin-workspace/adminModel.js'

const tally = (rows, key, keys) => Object.fromEntries(keys.map(value => [value, rows.filter(row => row[key] === value).length]))
const failure = (status, message) => Object.assign(new Error(message), { status })
const pageOf = (rows, { page = 1, pageSize = 25 }) => ({
  data: rows.slice((page - 1) * pageSize, page * pageSize),
  page: { number: page, size: pageSize, totalItems: rows.length, totalPages: Math.ceil(rows.length / pageSize) },
})
const byName = (left, right) => left.fullName.localeCompare(right.fullName) || left.userId.localeCompare(right.userId)

export function createFixtureSource({ users, organizations }) {
  const reference = organizationId => {
    const row = organizations.find(entry => entry.organizationId === organizationId)
    return row ? { organizationId: row.organizationId, name: row.name, type: row.type, status: row.status } : null
  }
  const toUser = user => ({ userId: user.userId, fullName: user.fullName, email: user.email, organization: user.organizationId ? reference(user.organizationId) : null,
    roles: [...user.roles], status: user.status, createdAt: user.createdAt })
  const members = organizationId => users.filter(user => user.organizationId === organizationId)
  const summary = row => ({ ...row, memberCount: members(row.organizationId).length, activeMemberCount: members(row.organizationId).filter(user => user.status === 'ACTIVE').length })
  const roleCounts = rows => Object.fromEntries([platformRole, ...businessRoles].map(role => [role, rows.filter(user => user.roles.includes(role)).length]))
  return {
    kind: 'illustrative',
    settings: async () => ({ idleTimeoutSeconds: 900, absoluteLifetimeSeconds: 28800 }),
    dashboard: async () => ({
      totalAccounts: users.length, accountStatuses: tally(users, 'status', accountStatuses),
      totalOrganizations: organizations.length, organizationStatuses: tally(organizations, 'status', ['ACTIVE', 'INACTIVE']),
      organizationTypes: tally(organizations, 'type', organizationTypes), roleAssignments: roleCounts(users),
      activeAdministrators: users.filter(user => !user.organizationId && user.status === 'ACTIVE' && user.roles.includes(platformRole)).length,
    }),
    users: async query => pageOf(filterUsers(users, query).sort(byName).map(toUser), query),
    user: async userId => { const user = users.find(entry => entry.userId === userId); if (!user) throw failure(404, 'No record matches this identifier.'); return toUser(user) },
    organizations: async query => pageOf(organizations.filter(row => (!query.type || query.type === 'ALL' || row.type === query.type)
      && (!query.status || query.status === 'ALL' || row.status === query.status)
      && (!query.search || row.name.toLocaleLowerCase().includes(query.search.toLocaleLowerCase())))
      .sort((left, right) => left.name.localeCompare(right.name)).map(summary), query),
    organization: async organizationId => {
      const row = organizations.find(entry => entry.organizationId === organizationId)
      if (!row) throw failure(404, 'No record matches this identifier.')
      const people = members(organizationId).sort(byName)
      return { organization: summary(row), members: people.slice(0, 100).map(({ userId, fullName, email, roles, status }) => ({ userId, fullName, email, roles: [...roles], status })), roleAssignments: roleCounts(people) }
    },
  }
}

/** Simulates the server's 503 so the preview can show the unavailable state. */
const unavailable = async () => { throw failure(503, 'The administration service is temporarily unavailable. Try again.') }
export const unavailableSource = { kind: 'illustrative',
    settings: async () => ({ idleTimeoutSeconds: 900, absoluteLifetimeSeconds: 28800 }), settings: unavailable, dashboard: unavailable, users: unavailable, user: unavailable, organizations: unavailable, organization: unavailable }

function filterUsers(users, { status = 'ALL', search = '', organizationId = 'ALL', role = 'ALL' } = {}) {
  const needle = search.trim().toLocaleLowerCase()
  return users.filter(user => (status === 'ALL' || user.status === status)
    && (organizationId === 'ALL' || (organizationId === 'PLATFORM' ? !user.organizationId : user.organizationId === organizationId))
    && (role === 'ALL' || user.roles.includes(role))
    && (!needle || user.fullName.toLocaleLowerCase().includes(needle) || user.email.toLocaleLowerCase().includes(needle)))
}
