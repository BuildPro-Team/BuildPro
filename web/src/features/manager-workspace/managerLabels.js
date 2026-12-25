// Display labels and tones for persisted API states, shared by the Manager screens (labels are translated at render).
export const requestTone = { DRAFT: 'neutral', PENDING_APPROVAL: 'warning', MODIFICATION_REQUESTED: 'accent', APPROVED: 'success', REJECTED: 'error' }
export const rfqTone = { ISSUED: 'success', DRAFT: 'neutral', CANCELLED: 'error' }
export const rfqLabel = { ISSUED: 'Issued', DRAFT: 'Draft', CANCELLED: 'Cancelled' }
export const fulfillmentLabel = { AWAITING: 'Awaiting receipt', PARTIAL: 'Partially fulfilled', FULFILLED: 'Fulfilled', UNKNOWN: 'Fulfillment unavailable' }
export const fulfillmentTone = { AWAITING: 'neutral', PARTIAL: 'warning', FULFILLED: 'success', UNKNOWN: 'neutral' }
export const shipmentLabel = { PREPARING: 'Preparing', DISPATCHED: 'Dispatched', DELIVERED: 'Delivered' }
export const shipmentTone = { PREPARING: 'neutral', DISPATCHED: 'warning', DELIVERED: 'success' }
