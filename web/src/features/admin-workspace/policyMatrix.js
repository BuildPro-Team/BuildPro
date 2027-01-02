// Operation-level access matrix for the Roles & Permissions explorer. "verified" cells were read from the server's
// role gates (ASP.NET Core [Authorize(Roles = …)] attributes in BuildPro.Api/Controllers, inspected 2026-12-10) or the
// implemented application policies documented in docs/implementation. System Administrator read access is "verified"
// against the AdminController (organization-less, active platform accounts only). Business-account role/status changes and
// organization registration/status are implemented there; account provisioning through the API and a telemetry stream
// remain "proposed". Nothing here is editable.

export const matrixRoles = ['SYSTEM_ADMINISTRATOR', 'MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
// Cell values: 'allowed' (scoped), 'own' (own/assigned records), 'read' (read-only), 'none' (not granted), 'proposed'.
const row = (group, operation, scope, evidence, cells) => ({ group, operation, scope, evidence, cells })
const cells = (admin, manager, engineer, procurement, supplier) => ({ SYSTEM_ADMINISTRATOR: admin, MANAGER: manager, SITE_ENGINEER: engineer, PROCUREMENT_OFFICER: procurement, SUPPLIER: supplier })

export const policyRows = [
  row('Platform administration', 'Read platform identity metrics', 'Account, organization and role counts', 'verified', cells('read', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Read the user and organization directory', 'Identity metadata only; no tenant business records', 'verified', cells('read', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Change business-account roles and status', 'Organization accounts only; platform accounts are protected', 'verified', cells('allowed', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Register organizations and change their status', 'Tenant registration and status; records are kept', 'verified', cells('allowed', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Read sanitized system status', 'API, database and schema availability', 'verified', cells('read', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Manage user accounts', 'Account provisioning awaits the credential policy (operator tool meanwhile)', 'proposed', cells('proposed', 'none', 'none', 'none', 'none')),
  row('Platform administration', 'Observability and telemetry', 'Sanitized service events', 'proposed', cells('proposed', 'none', 'none', 'none', 'none')),
  row('Projects & tasks', 'Create tasks and change task details', 'Organization and project scope', 'verified', cells('none', 'allowed', 'none', 'none', 'none')),
  row('Projects & tasks', 'Start, complete and add task requirements', 'Assigned engineer or Manager', 'verified', cells('none', 'allowed', 'own', 'none', 'none')),
  row('Material requests', 'Create and edit requests', 'Own draft or returned requests', 'verified', cells('none', 'none', 'own', 'none', 'none')),
  row('Material requests', 'Approve, reject or return requests', 'Another user’s request on an active project', 'verified', cells('none', 'allowed', 'none', 'none', 'none')),
  row('RFQs & quotations', 'Create, edit, issue and cancel RFQs', 'Assigned project procurement', 'verified', cells('none', 'none', 'none', 'allowed', 'none')),
  row('RFQs & quotations', 'Read RFQs, quotations and comparisons', 'Buyer organization scope', 'verified', cells('none', 'read', 'none', 'allowed', 'none')),
  row('RFQs & quotations', 'Draft and submit quotations', 'Invited supplier only', 'verified', cells('none', 'none', 'none', 'none', 'own')),
  row('Purchase orders', 'Issue purchase orders', 'Procurement Officer authority', 'verified', cells('none', 'none', 'none', 'allowed', 'none')),
  row('Purchase orders', 'Read purchase orders', 'Buyer organization or fulfilling supplier', 'verified', cells('none', 'read', 'none', 'read', 'own')),
  row('Deliveries & receiving', 'Create, dispatch and deliver shipments', 'Fulfilling supplier only', 'verified', cells('none', 'none', 'none', 'none', 'own')),
  row('Deliveries & receiving', 'Confirm physical receipt', 'Assigned Site Engineer', 'verified', cells('none', 'none', 'own', 'none', 'none')),
  row('Deliveries & receiving', 'Read shipments', 'Buyer organization or own supplier shipments', 'verified', cells('none', 'read', 'read', 'read', 'own')),
  row('Communication', 'Start conversations', 'Resource participants in the buyer organization', 'verified', cells('none', 'allowed', 'allowed', 'allowed', 'none')),
]

export const roleProfiles = {
  SYSTEM_ADMINISTRATOR: { scope: 'Platform scope', summary: 'Platform account without an organization. Reads the identity and tenant directory, changes business-account roles and status, and registers or (de)activates organizations through the Admin API. Platform accounts are managed by the operator tool.', boundary: 'Never inherits business-role access to projects, requests, RFQs, quotations, orders, deliveries or tenant conversations.', status: 'verified' },
  MANAGER: { scope: 'Construction company', summary: 'Owns projects, team membership, task planning and material request decisions.', boundary: 'Reads commercial records; cannot issue RFQs or purchase orders.', status: 'verified' },
  SITE_ENGINEER: { scope: 'Construction company', summary: 'Executes assigned tasks, plans material requirements, raises material requests and confirms receipts.', boundary: 'Writes only own requests and assigned tasks; no commercial authority.', status: 'verified' },
  PROCUREMENT_OFFICER: { scope: 'Construction company', summary: 'Runs RFQs, compares quotations and issues purchase orders for assigned projects.', boundary: 'No material request decisions or site receiving.', status: 'verified' },
  SUPPLIER: { scope: 'Supplier organization', summary: 'Maintains its catalog, answers invitations, fulfills orders and dispatches shipments.', boundary: 'Sees only its own invitations, quotations, orders and shipments.', status: 'verified' },
}
