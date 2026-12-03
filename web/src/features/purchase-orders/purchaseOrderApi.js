import { projectIdPattern } from '../project-management/projectValidation.js'

const version = /^"po-selection-v1\.[0-9a-f]{64}"$/u
const decimal = /^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$/u

export function selectionQuantity(value) {
  if (typeof value !== 'string' || !decimal.test(value)) return null
  const [whole, fraction = ''] = value.split('.')
  return BigInt(whole + fraction.padEnd(3, '0'))
}

function failure(status, code) {
  const messages = {
    PO_ALLOCATION_CONFLICT: 'An ordered quantity exceeds the offer or remaining RFQ demand.',
    PO_OFFER_INELIGIBLE: 'This offer is no longer available for selection. Reload the comparison.',
    PO_STATE_CONFLICT: 'This RFQ is no longer open for purchase orders.',
    AUTH_CSRF_INVALID: 'The security check expired. Review the comparison and try again.',
  }
  const message = messages[code] ?? (
    status === 412 || status === 428 ? 'The comparison changed. Reload it before issuing an order.'
      : status === 401 ? 'Your session has ended. Sign in again.'
      : status === 403 || status === 404 ? 'This procurement resource is unavailable to your account.'
      : status === 422 ? 'Check the selected lines and quantities.'
      : 'The result is unavailable. Reload before trying again.'
  )
  return Object.assign(new Error(message), { status, code })
}

function invalid() { throw failure(503, 'INVALID_RESPONSE') }
function id(value) {
  if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid()
  return value.toLowerCase()
}

export function createPurchaseOrderApi(request) {
  async function call(path, options) {
    try { return await request(path, options) }
    catch (error) {
      if (error.name === 'AbortError') throw error
      throw failure(error.status, error.code)
    }
  }
  function detail(data, orderId) {
    if (!data?.order || !Array.isArray(data.items) || typeof data.total !== 'string') invalid()
    const receivedId = id(data.order.purchaseOrderId)
    if (orderId && receivedId !== id(orderId)) invalid()
    return data
  }
  const orders = supplier => (supplier ? '/supplier' : '') + '/purchase-orders'
  return {
    async compare(rfqId, signal) {
      const { data, etag } = await call('/rfqs/' + id(rfqId) + '/quotation-comparison', { signal })
      if (!version.test(etag) || data?.rfqId !== id(rfqId) || !Array.isArray(data.demand) ||
        !Array.isArray(data.offers) || !Number.isFinite(Date.parse(data.submissionDeadline)) || typeof data.canIssue !== 'boolean') invalid()
      return { comparison: data, etag }
    },
    async issue(rfqId, body, etag, signal) {
      if (!version.test(etag)) throw failure(428, 'PO_PRECONDITION_REQUIRED')
      const { data } = await call('/rfqs/' + id(rfqId) + '/purchase-orders', { method: 'POST', body, ifMatch: etag, signal })
      return detail(data)
    },
    async list(supplier, page, signal) {
      const { data } = await call(orders(supplier) + '?page=' + page, { signal })
      if (!Array.isArray(data?.data) || !data.page) invalid()
      data.data.forEach(row => id(row.purchaseOrderId))
      return data
    },
    async detail(supplier, orderId, signal) {
      const { data } = await call(orders(supplier) + '/' + id(orderId), { signal })
      return detail(data, orderId)
    },
  }
}
