// Presentation of the existing shipment lifecycle (PREPARING → DISPATCHED → DELIVERED) plus on-site receipt
// progress. It only reads fields the API already returns; it implies no live tracking.
const order = ['PREPARING', 'DISPATCHED', 'DELIVERED']

export function deliveryTimeline(shipment) {
  const position = order.indexOf(shipment?.status)
  if (position < 0) return null
  const total = shipment.itemCount ?? 0
  const received = shipment.confirmedCount ?? 0
  const fullyReceived = total > 0 && received >= total
  const state = index => index < position ? 'done' : index === position ? 'current' : 'upcoming'
  return [
    { key: 'preparing', label: 'Preparing', icon: 'package', state: state(0), at: null },
    { key: 'dispatched', label: 'Dispatched', icon: 'delivery', state: state(1), at: shipment.dispatchedAt ?? null },
    { key: 'delivered', label: 'Delivered', icon: 'warehouse', state: position === 2 ? 'done' : 'upcoming', at: shipment.deliveredAt ?? null },
    { key: 'received', label: 'Received on site', icon: 'clipboardCheck', state: position < 2 ? 'upcoming' : fullyReceived ? 'done' : 'current',
      at: null, progress: { received, total } },
  ]
}
