import { useSyncExternalStore } from 'react'

const routeEvent = 'buildpro:navigate'
// `state` carries a one-shot UI intent for the destination page (for example, opening a create form); it never
// carries data or permissions, and the destination still applies its own access checks.
export function navigate(path, { replace = false, state = null } = {}) {
  if (!path.startsWith('/') || path.startsWith('//')) return
  if (location.pathname === path) return
  history[replace ? 'replaceState' : 'pushState'](state, '', path)
  window.dispatchEvent(new Event(routeEvent))
}
const subscribe = listener => {
  window.addEventListener('popstate', listener); window.addEventListener(routeEvent, listener)
  return () => { window.removeEventListener('popstate', listener); window.removeEventListener(routeEvent, listener) }
}
export const usePath = () => useSyncExternalStore(subscribe, () => location.pathname)
export function followLink(event) {
  if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
  event.preventDefault(); navigate(new URL(event.currentTarget.href).pathname)
}
export function supplierPath(path) { return path === '/supplier-catalog' || path.startsWith('/supplier-catalog/') }
export function supplierRfqPath(path) { return /^\/supplier\/rfqs(?:\/[0-9a-f-]{36})?$/i.test(path) }
export function buyerRfqPath(path) { return /^\/rfqs\/[0-9a-f-]{36}$/i.test(path) }
export function quotationRoute(path) {
  const workspace = path.match(/^\/(supplier\/)?rfqs\/([0-9a-f-]{36})\/quotations$/i)
  if (workspace) return { supplier: Boolean(workspace[1]), rfqId: workspace[2] }
  const buyer = path.match(/^\/quotations\/([0-9a-f-]{36})$/i)
  return buyer ? { quotationId: buyer[1] } : null
}
// Buyer quotation views are reached from a Project RFQ; Supplier quotation work belongs to RFQ Invitations.
export function buyerQuotationPath(path) { const route = quotationRoute(path); return Boolean(route && !route.supplier) }
export function supplierQuotationPath(path) { return Boolean(quotationRoute(path)?.supplier) }
export function purchaseOrderRoute(path) {
  const comparison = path.match(/^\/rfqs\/([0-9a-f-]{36})\/quotation-comparison$/i)
  if (comparison) return { rfqId: comparison[1] }
  const orders = path.match(/^\/(supplier\/)?purchase-orders(?:\/([0-9a-f-]{36}))?$/i)
  return orders ? { supplier: Boolean(orders[1]), orderId: orders[2] } : null
}
export function deliveryRoute(path) {
  const shipment = path.match(/^\/(supplier\/)?deliveries(?:\/([0-9a-f-]{36}))?$/i)
  if (shipment) return { supplier: Boolean(shipment[1]), deliveryId: shipment[2] }
  const order = path.match(/^\/(supplier\/)?purchase-orders\/([0-9a-f-]{36})\/deliveries$/i)
  return order ? { supplier: Boolean(order[1]), orderId: order[2] } : null
}
export function messagingRoute(path) {
  const create = path.match(/^\/messages\/new\/(PROJECT|RFQ|PO|DELIVERY)\/([0-9a-f-]{36})$/i)
  if (create) return { contextType: create[1].toUpperCase(), resourceId: create[2] }
  const thread = path.match(/^\/messages(?:\/([0-9a-f-]{36}))?$/i)
  return thread ? { conversationId: thread[1] } : null
}
export const newConversationPath = (type, id) => `/messages/new/${type}/${id}`
// Project-scoped areas: team directory, task board, material requests, approval center (optionally one request) and RFQs.
export function projectArea(path) {
  const match = path.match(/^\/projects\/([0-9a-f-]{36})\/(team|tasks|material-requests|approvals|rfqs)(?:\/([0-9a-f-]{36}))?$/i)
  if (!match || (match[3] && match[2] !== 'approvals')) return null
  return { projectId: match[1].toLowerCase(), area: match[2], requestId: match[3]?.toLowerCase() }
}
// Site Engineer Material Request builder: new request for a Project (optionally for one Task) or edit an existing one.
export function requestBuilderRoute(path) {
  const created = path.match(/^\/projects\/([0-9a-f-]{36})\/material-requests\/new(?:\/([0-9a-f-]{36}))?$/i)
  if (created) return { projectId: created[1].toLowerCase(), taskId: created[2]?.toLowerCase() }
  const edited = path.match(/^\/material-requests\/([0-9a-f-]{36})\/edit$/i)
  return edited ? { requestId: edited[1].toLowerCase() } : null
}
// Procurement Officer RFQ builder (new draft for a Project, or edit an existing draft) and purchase-order issuance for one
// RFQ (optionally with a chosen quotation). Paths only select screens; the server authorizes every read and write.
export function rfqBuilderRoute(path) {
  const created = path.match(/^\/projects\/([0-9a-f-]{36})\/rfqs\/new$/i)
  if (created) return { projectId: created[1].toLowerCase() }
  const edited = path.match(/^\/rfqs\/([0-9a-f-]{36})\/edit$/i)
  return edited ? { rfqId: edited[1].toLowerCase() } : null
}
export function orderIssueRoute(path) {
  const match = path.match(/^\/rfqs\/([0-9a-f-]{36})\/purchase-orders\/new(?:\/([0-9a-f-]{36}))?$/i)
  return match ? { rfqId: match[1].toLowerCase(), quotationId: match[2]?.toLowerCase() } : null
}
const adminSections = ['users', 'organizations', 'roles', 'monitoring', 'settings']
export function adminRoute(path) {
  if (path === '/admin') return { section: 'dashboard' }
  const match = path.match(/^\/admin\/([a-z]+)(?:\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}))?$/i)
  if (!match || !adminSections.includes(match[1]) || (match[2] && !['users', 'organizations'].includes(match[1]))) return null
  return match[2] ? { section: match[1], id: match[2].toLowerCase() } : { section: match[1] }
}
export const adminLink = path => path === 'dashboard' ? '/admin' : `/admin/${path}`
export const adminNavigation = [
  ['dashboard', 'Admin Dashboard', 'dashboard'],
  ['users', 'User Management', 'users'],
  ['organizations', 'Organization Management', 'projects'],
  ['roles', 'Roles & Permissions', 'lock'],
  ['monitoring', 'System Monitoring & Logs', 'activity'],
  ['settings', 'System Settings', 'clipboardCheck'],
].map(([key, label, icon]) => ({ key, label, icon, href: adminLink(key) }))

export function privatePath(path) {
  return path === '/' || path === '/account' || adminRoute(path) !== null || path === '/catalog' || path === '/notifications' || supplierPath(path) || supplierRfqPath(path) || buyerRfqPath(path) || quotationRoute(path) !== null || purchaseOrderRoute(path) !== null || deliveryRoute(path) !== null || messagingRoute(path) !== null || path === '/projects'
    || projectArea(path) !== null || requestBuilderRoute(path) !== null || rfqBuilderRoute(path) !== null || orderIssueRoute(path) !== null || /^\/tasks\/[0-9a-f-]{36}$/i.test(path)
    || /^\/projects\/[0-9a-f-]{36}(?:\/(?:material-requests|rfqs))?$/i.test(path)
    || /^\/material-requests\/[0-9a-f-]{36}$/i.test(path)
}
