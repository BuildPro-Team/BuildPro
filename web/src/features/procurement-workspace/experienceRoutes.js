// Path → screen selection for the Procurement Officer and Supplier architectural experiences. Paths not listed here
// keep their existing shared screens (purchase-order lists and details, submitted quotations, messages, notifications,
// Projects). Selecting a screen grants nothing: the server authorizes every request the screen makes.
import { orderIssueRoute, rfqBuilderRoute } from '../../app/navigation.js'
import { supplierManage, supplierRoot } from '../supplier-catalog/supplierValidation.js'

const uuid = '([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})'
const match = (path, pattern) => path.match(new RegExp(`^${pattern}$`, 'iu'))
export const supplierListingsPath = supplierRoot + '/listings'

export function procurementScreen(path) {
  if (path === '/dashboard') return { screen: 'dashboard' }
  if (path === '/catalog') return { screen: 'catalog' }
  if (path === supplierRoot) return { screen: 'suppliers' }
  let found = match(path, `${supplierRoot}/${uuid}`)
  if (found) return { screen: 'suppliers', supplierId: found[1].toLowerCase() }
  const builder = rfqBuilderRoute(path)
  if (builder) return { screen: 'builder', ...builder }
  const order = orderIssueRoute(path)
  if (order) return { screen: 'order', ...order }
  if ((found = match(path, `/projects/${uuid}/rfqs`))) return { screen: 'rfqs', projectId: found[1].toLowerCase() }
  if ((found = match(path, `/rfqs/${uuid}`))) return { screen: 'rfqs', rfqId: found[1].toLowerCase() }
  if ((found = match(path, `/rfqs/${uuid}/quotation-comparison`))) return { screen: 'comparison', rfqId: found[1].toLowerCase() }
  return null
}

export function supplierScreen(path) {
  if (path === '/dashboard') return { screen: 'dashboard' }
  if (path === supplierManage) return { screen: 'profile' }
  if (path === supplierListingsPath) return { screen: 'listings' }
  if (path === '/supplier/rfqs') return { screen: 'invitations' }
  let found = match(path, `/supplier/rfqs/${uuid}`)
  if (found) return { screen: 'invitation', rfqId: found[1].toLowerCase() }
  if ((found = match(path, `/supplier/rfqs/${uuid}/quotations`))) return { screen: 'quotation', rfqId: found[1].toLowerCase() }
  if ((found = match(path, `/supplier/purchase-orders/${uuid}/deliveries`))) return { screen: 'fulfillment', orderId: found[1].toLowerCase() }
  if (path === '/supplier/deliveries') return { screen: 'shipments' }
  if ((found = match(path, `/supplier/deliveries/${uuid}`))) return { screen: 'shipments', deliveryId: found[1].toLowerCase() }
  return null
}
