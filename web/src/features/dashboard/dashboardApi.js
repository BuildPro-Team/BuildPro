import { projectIdPattern } from '../project-management/projectValidation.js'

export const dashboardViews = {
  MANAGER: {
    label: 'Manager',
    scope: 'Projects across your organization',
    metrics: {
      activeProjects: 'Active projects', completedProjects: 'Completed projects',
      tasksNotStarted: 'Tasks not started', tasksInProgress: 'Tasks in progress', tasksCompleted: 'Completed tasks', overdueTasks: 'Overdue tasks',
      pendingApprovals: 'Pending approvals', approvedRequests: 'Approved requests',
      openRfqs: 'Open RFQs', ordersAwaitingFulfillment: 'Orders awaiting fulfillment',
      inTransitShipments: 'Shipments in transit', overdueShipments: 'Overdue shipments',
    },
    preview: { title: 'Requests awaiting your decision', path: '/material-requests/' },
  },
  PROCUREMENT_OFFICER: {
    label: 'Procurement Officer',
    scope: 'Projects you are currently assigned to',
    metrics: {
      approvedRequests: 'Approved requests', draftRfqs: 'Draft RFQs', openRfqs: 'Open RFQs',
      submittedQuotations: 'Submitted quotations', issuedOrders: 'Issued purchase orders',
      ordersAwaitingFulfillment: 'Orders awaiting fulfillment',
    },
    preview: { title: 'Open RFQs by deadline', path: '/rfqs/' },
  },
  SITE_ENGINEER: {
    label: 'Site Engineer',
    scope: 'Projects you are currently assigned to',
    metrics: {
      activeProjects: 'Active projects', completedProjects: 'Completed projects',
      tasksNotStarted: 'Tasks not started', tasksInProgress: 'Tasks in progress', tasksCompleted: 'Completed tasks', overdueTasks: 'Overdue tasks',
      draftRequests: 'Draft requests', pendingRequests: 'Requests awaiting approval',
      returnedRequests: 'Requests returned for changes', approvedRequests: 'Approved requests',
      rejectedRequests: 'Rejected requests', pendingReceivingLines: 'Shipment lines awaiting receipt',
    },
    preview: { title: 'Shipments awaiting receipt', path: '/deliveries/' },
  },
  SUPPLIER: {
    label: 'Supplier',
    scope: 'Invitations, orders and shipments for your organization',
    metrics: {
      issuedInvitations: 'Issued RFQ invitations', openInvitations: 'Open RFQ invitations',
      draftQuotations: 'Draft quotations', submittedQuotations: 'Submitted quotations',
      issuedOrders: 'Issued purchase orders', preparingShipments: 'Shipments preparing',
      inTransitShipments: 'Shipments in transit', deliveredShipments: 'Delivered shipments',
    },
    preview: { title: 'Open invitations by deadline', path: '/supplier/rfqs/' },
  },
}

export const metricDescriptions = {
  overdueTasks: 'Unfinished Tasks due before today (UTC).',
  pendingApprovals: 'Requests from other users on active projects.',
  approvedRequests: 'Includes requests already sourced.',
  openRfqs: 'Issued RFQs with a response deadline still ahead.',
  openInvitations: 'Invitations with a response deadline still ahead.',
  ordersAwaitingFulfillment: 'At least one line has less accepted quantity than ordered.',
  overdueShipments: 'Preparing or in-transit shipments due before today (UTC).',
  pendingReceivingLines: 'Delivered shipment lines without a confirmed receipt.',
}

export function dashboardRoles(user) {
  return user.organizationId ? Object.keys(dashboardViews).filter(role => user.roles.includes(role)) : []
}

function invalidResponse() {
  return Object.assign(new Error('The dashboard response could not be verified.'), { status: 503 })
}

export async function readDashboard(request, role, signal) {
  if (!Object.hasOwn(dashboardViews, role)) throw invalidResponse()
  let data
  try {
    ({ data } = await request('/dashboard?role=' + role, { signal }))
  } catch (error) {
    if (error.name === 'AbortError') throw error
    const message = error.status === 403 ? 'This dashboard is unavailable to your account.'
      : error.status === 401 ? 'Your session has ended. Sign in again.'
      : 'The dashboard could not be loaded. Try again.'
    throw Object.assign(new Error(message), { status: error.status })
  }

  const view = dashboardViews[role]
  if (data?.role !== role || !data.counts || !Array.isArray(data.preview) || data.preview.length > 5) throw invalidResponse()
  const metrics = Object.entries(view.metrics).map(([key, label]) => {
    const count = data.counts[key]
    if (!Number.isSafeInteger(count) || count < 0) throw invalidResponse()
    return { key, label, count, description: metricDescriptions[key] }
  })
  const preview = data.preview.map(row => {
    if (!row || typeof row.id !== 'string' || !projectIdPattern.test(row.id)
      || typeof row.title !== 'string' || !row.title.trim()) throw invalidResponse()
    return { href: view.preview.path + row.id.toLowerCase(), title: row.title }
  })
  return { metrics, preview }
}
