import { projectIdPattern } from '../project-management/projectValidation.js'

const tagPattern = /^"delivery-v1\.[0-9a-f]{64}"$/u

export const canViewBuyerDeliveries = user => Boolean(user?.organizationId && user.roles?.some(role =>
  ['SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'MANAGER'].includes(role)))

function failure(status, code) {
  const messages = {
    DELIVERY_SHIPMENT_CAPACITY: 'One shipment quantity exceeds the available amount. Reload the order and check its quantities.',
    DELIVERY_UNRECONCILED: 'Discrepancy quantities must explain the unaccepted portion of the shipment.',
    DELIVERY_ALREADY_RECEIVED: 'This line already has a confirmed receipt. Reload to view it.',
    DELIVERY_STATE_CONFLICT: 'The shipment status prevents this action. Reload the shipment.',
    DELIVERY_PROJECT_INACTIVE: 'The Project is completed. New shipments are unavailable.',
    AUTH_CSRF_INVALID: 'The security check expired. Review the information and try again.',
  }
  return Object.assign(new Error(messages[code] ?? (
    status === 401 ? 'Your session has ended. Sign in again.'
      : status === 403 || status === 404 ? 'This delivery resource is unavailable to your account.'
      : status === 412 || status === 428 ? 'Delivery information changed. Reload before retrying.'
      : status === 422 ? 'Check the quantities and discrepancy details.'
      : 'The result could not be confirmed. Reload before trying again.'
  )), { status, code })
}

function invalid() { throw failure(503, 'INVALID_RESPONSE') }
function id(value) {
  if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid()
  return value.toLowerCase()
}

export function createDeliveryApi(request) {
  const prefix = supplier => supplier ? '/supplier' : ''
  const shipments = supplier => prefix(supplier) + '/deliveries'
  const fulfillment = (supplier, orderId) => prefix(supplier) + '/purchase-orders/' + id(orderId) + '/deliveries'

  async function call(path, options) {
    try { return await request(path, options) }
    catch (error) {
      if (error.name === 'AbortError') throw error
      throw failure(error.status, error.code)
    }
  }

  function versioned(response, { deliveryId, orderId, workspace = false } = {}) {
    const { data, etag } = response
    if (!tagPattern.test(etag) || !data) invalid()
    if (workspace) {
      if (data.order?.purchaseOrderId !== id(orderId) || !Array.isArray(data.lines) || !Array.isArray(data.shipments)) invalid()
    } else {
      const receivedId = id(data.shipment?.deliveryId)
      if (deliveryId && receivedId !== id(deliveryId) || !Array.isArray(data.items) || !Array.isArray(data.fulfillment)) invalid()
    }
    return { data, etag }
  }

  async function write(path, method, etag, body, signal, expected) {
    if (!tagPattern.test(etag)) throw failure(428, 'DELIVERY_PRECONDITION_REQUIRED')
    return versioned(await call(path, { method, ifMatch: etag, body, signal }), expected)
  }
  return {
    async list(supplier, page, signal) {
      const { data } = await call(shipments(supplier) + '?page=' + page, { signal })
      if (!Array.isArray(data?.data) || !data.page) invalid()
      return data
    },
    async detail(supplier, deliveryId, signal) {
      return versioned(await call(shipments(supplier) + '/' + id(deliveryId), { signal }), { deliveryId })
    },
    async workspace(supplier, orderId, signal) {
      return versioned(await call(fulfillment(supplier, orderId), { signal }), { orderId, workspace: true })
    },
    create(orderId, etag, body, signal) {
      return write(fulfillment(true, orderId), 'POST', etag, body, signal)
    },
    logistics(deliveryId, action, etag, body, signal) {
      return write(shipments(true) + '/' + id(deliveryId) + '/' + action, action === 'expected-date' ? 'PUT' : 'POST',
        etag, body, signal, { deliveryId })
    },
    receive(deliveryId, itemId, etag, body, signal) {
      return write(shipments(false) + '/' + id(deliveryId) + '/items/' + id(itemId) + '/receive',
        'POST', etag, body, signal, { deliveryId })
    },
  }
}
