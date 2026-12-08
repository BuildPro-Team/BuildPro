import { useSyncExternalStore } from 'react'

const routeEvent = 'buildpro:navigate'
export function navigate(path, { replace = false } = {}) {
  if (!path.startsWith('/') || path.startsWith('//')) return
  if (location.pathname === path) return
  history[replace ? 'replaceState' : 'pushState'](null, '', path)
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
export function privatePath(path) {
  return path === '/' || path === '/catalog' || path === '/notifications' || supplierPath(path) || supplierRfqPath(path) || buyerRfqPath(path) || quotationRoute(path) !== null || purchaseOrderRoute(path) !== null || deliveryRoute(path) !== null || messagingRoute(path) !== null || path === '/projects'
    || /^\/projects\/[0-9a-f-]{36}(?:\/(?:material-requests|rfqs))?$/i.test(path)
    || /^\/material-requests\/[0-9a-f-]{36}$/i.test(path)
}
