import { projectIdPattern } from '../project-management/projectValidation.js'

function invalid() {
  return Object.assign(new Error('Notifications returned an invalid response.'), { status: 503 })
}

function identifier(value) {
  if (typeof value !== 'string' || !projectIdPattern.test(value)) throw invalid()
  return value.toLowerCase()
}

export function destinationPath({ resourceType, resourceId, supplier }) {
  const id = identifier(resourceId)
  if (typeof supplier !== 'boolean') throw invalid()
  switch (resourceType) {
    case 'MATERIAL_REQUEST': return '/material-requests/' + id
    case 'RFQ': return '/supplier/rfqs/' + id
    case 'QUOTATION': return '/quotations/' + id
    case 'PURCHASE_ORDER': return (supplier ? '/supplier' : '') + '/purchase-orders/' + id
    case 'DELIVERY': return (supplier ? '/supplier' : '') + '/deliveries/' + id
    case 'CONVERSATION': return '/messages/' + id
    default: throw invalid()
  }
}

export function createNotificationApi(request) {
  async function call(path, options) {
    try {
      return (await request('/notifications' + path, options)).data
    } catch (error) {
      if (error.name === 'AbortError') throw error
      const message = error.status === 404 ? 'This notification or its resource is unavailable to your account.'
        : error.status === 401 ? 'Your session has ended. Sign in again.'
        : 'Notifications could not be updated. Try again.'
      throw Object.assign(new Error(message), { status: error.status })
    }
  }
  return {
    async list(cursor, signal) {
      const result = await call(cursor ? '?cursor=' + identifier(cursor) : '', { signal })
      if (!Array.isArray(result?.data) || result.data.some(row => {
        identifier(row?.notificationId)
        return typeof row.content !== 'string' || typeof row.isRead !== 'boolean' || !Number.isFinite(Date.parse(row.createdAt))
      })) throw invalid()
      if (result.nextCursor != null) identifier(result.nextCursor)
      return result
    },
    async count(signal) {
      const result = await call('/unread-count', { signal })
      if (!Number.isSafeInteger(result?.count) || result.count < 0) throw invalid()
      return result.count
    },
    async open(id, signal) {
      return destinationPath(await call('/' + identifier(id) + '/destination', { signal }))
    },
    markRead(id, signal) {
      return call('/' + identifier(id) + '/mark-read', { method: 'POST', signal })
    },
  }
}
