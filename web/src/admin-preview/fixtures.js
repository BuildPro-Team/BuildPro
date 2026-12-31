// SYNTHETIC, ILLUSTRATIVE DATA for the local Admin Design Preview only. Imported solely by the dev-only
// admin-preview entry; never by the production application. All people and organizations are fictional.
const id = n => `0d1a7e5c-0000-4000-8000-${String(n).padStart(12, '0')}`

export const previewViewerId = id(1)

export const previewOrganizations = [
  { organizationId: id(101), name: 'Sample Northline Structural', type: 'CONSTRUCTION_COMPANY', status: 'ACTIVE', createdAt: '2026-03-14T08:00:00Z' },
  { organizationId: id(102), name: 'Sample Harborview Builders', type: 'CONSTRUCTION_COMPANY', status: 'ACTIVE', createdAt: '2026-04-02T08:00:00Z' },
  { organizationId: id(103), name: 'Sample Cedar Civil Works', type: 'CONSTRUCTION_COMPANY', status: 'INACTIVE', createdAt: '2026-05-21T08:00:00Z' },
  { organizationId: id(104), name: 'Sample Atlas Steel Supply', type: 'SUPPLIER', status: 'ACTIVE', createdAt: '2026-03-30T08:00:00Z' },
  { organizationId: id(105), name: 'Sample Meridian Aggregates', type: 'SUPPLIER', status: 'ACTIVE', createdAt: '2026-06-11T08:00:00Z' },
]

const user = (n, fullName, email, organizationId, roles, status, createdAt) => ({ userId: id(n), fullName, email, organizationId, roles, status, createdAt })
export const previewUsers = [
  user(1, 'Sample Platform Admin', 'admin@example.test', null, ['SYSTEM_ADMINISTRATOR'], 'ACTIVE', '2026-03-01T08:00:00Z'),
  user(2, 'Sample Lina Manager', 'lina@northline.example.test', id(101), ['MANAGER'], 'ACTIVE', '2026-03-15T08:00:00Z'),
  user(3, 'Sample Omar Engineer', 'omar@northline.example.test', id(101), ['SITE_ENGINEER'], 'ACTIVE', '2026-03-16T08:00:00Z'),
  user(4, 'Sample Rana Procurement', 'rana@northline.example.test', id(101), ['PROCUREMENT_OFFICER', 'SITE_ENGINEER'], 'ACTIVE', '2026-03-18T08:00:00Z'),
  user(5, 'Sample Karim Engineer', 'karim@northline.example.test', id(101), ['SITE_ENGINEER'], 'SUSPENDED', '2026-03-20T08:00:00Z'),
  user(6, 'Sample Hala Manager', 'hala@harborview.example.test', id(102), ['MANAGER', 'PROCUREMENT_OFFICER'], 'ACTIVE', '2026-04-03T08:00:00Z'),
  user(7, 'Sample Yousef Engineer', 'yousef@harborview.example.test', id(102), ['SITE_ENGINEER'], 'ACTIVE', '2026-04-05T08:00:00Z'),
  user(8, 'Sample Dana Manager', 'dana@cedar.example.test', id(103), ['MANAGER'], 'INACTIVE', '2026-05-22T08:00:00Z'),
  user(9, 'Sample Sami Supplier', 'sami@atlas.example.test', id(104), ['SUPPLIER'], 'ACTIVE', '2026-03-31T08:00:00Z'),
  user(10, 'Sample Noor Supplier', 'noor@atlas.example.test', id(104), ['SUPPLIER'], 'ACTIVE', '2026-04-01T08:00:00Z'),
  user(11, 'Sample Tariq Supplier', 'tariq@meridian.example.test', id(105), ['SUPPLIER'], 'ACTIVE', '2026-06-12T08:00:00Z'),
  user(12, 'Sample Maya Engineer', 'maya@harborview.example.test', id(102), ['SITE_ENGINEER'], 'INACTIVE', '2026-06-20T08:00:00Z'),
  user(13, 'Sample Ziad Procurement', 'ziad@harborview.example.test', id(102), ['PROCUREMENT_OFFICER'], 'ACTIVE', '2026-07-02T08:00:00Z'),
]

export const previewEvents = [
  { eventId: 'e1', timestamp: '2026-12-09T08:01:12Z', severity: 'INFO', service: 'auth', message: 'Sign-in succeeded for a business account.', correlationId: 'corr-7f2a91' },
  { eventId: 'e2', timestamp: '2026-12-09T08:04:40Z', severity: 'WARN', service: 'auth', message: 'Session idle limit reached; session ended.', correlationId: 'corr-7f2b03' },
  { eventId: 'e3', timestamp: '2026-12-09T08:10:05Z', severity: 'INFO', service: 'tenants', message: 'Organization status read for a supplier tenant.', correlationId: 'corr-7f2c55' },
  { eventId: 'e4', timestamp: '2026-12-09T08:15:31Z', severity: 'ERROR', service: 'auth', message: 'Sign-in rejected for a suspended account. token=abc123 should never appear.', correlationId: 'corr-7f2d10' },
  { eventId: 'e5', timestamp: '2026-12-09T08:20:02Z', severity: 'WARN', service: 'api', message: 'Request rate limit notice for one client.', correlationId: 'corr-7f2e77' },
  { eventId: 'e6', timestamp: '2026-12-09T08:25:48Z', severity: 'INFO', service: 'api', message: 'Health probe completed.', correlationId: 'corr-7f2f02' },
]

export const previewDirectory = { users: previewUsers, organizations: previewOrganizations }
export const emptyDirectory = { users: [], organizations: [] }
export const previewTelemetry = { source: 'Illustrative preview stream', events: previewEvents }
