// Pure presentation and validation helpers for the Procurement Officer and Supplier architectural workspaces.
// They reshape and check values the API returned; the server stays authoritative for every rule and state.
import { multiplyDecimal, sumDecimals } from '../manager-workspace/managerPresentation.js'

const businessRoles = ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
const onlyRole = (user, role) => Boolean(user?.organizationId && user.roles?.includes(role) &&
  !user.roles.some(other => other !== role && businessRoles.includes(other)))

/**
 * The architectural screens apply to single-role sessions, matching the Manager and Site Engineer experiences.
 * A person holding another business role keeps the shared screens, so no role's actions are hidden or merged.
 */
export const isProcurementExperience = user => onlyRole(user, 'PROCUREMENT_OFFICER')
export const isSupplierExperience = user => onlyRole(user, 'SUPPLIER')

// ---- Exact quantities (API quantities have at most three decimals; prices at most four). ----
const quantityPattern = /^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$/u
const pricePattern = /^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,4})?$/u
const daysPattern = /^(?:0|[1-9][0-9]{0,9})$/u
export const isQuantity = value => typeof value === 'string' && quantityPattern.test(value)
export const isPrice = value => typeof value === 'string' && pricePattern.test(value)
/** Quantity in thousandths as a BigInt, or null when the text is not a valid API quantity. */
export function milli(value) {
  if (!isQuantity(value)) return null
  const [whole, fraction = ''] = value.split('.')
  return BigInt(whole + fraction.padEnd(3, '0'))
}
export function fromMilli(units) {
  const digits = units.toString().padStart(4, '0')
  const fraction = digits.slice(-3).replace(/0+$/u, '')
  return digits.slice(0, -3) + (fraction ? '.' + fraction : '')
}
export const minQuantity = (...values) => {
  const parsed = values.map(milli)
  if (parsed.some(value => value === null)) return null
  return fromMilli(parsed.reduce((low, value) => value < low ? value : low))
}

/**
 * Checks one entered quantity against an upper limit. Returns an issue code or null. Input is never rounded:
 * more than three decimals, signs, exponents or separators are reported as invalid rather than corrected.
 */
export function quantityIssue(value, limit, { allowBlank = false } = {}) {
  const text = (value ?? '').trim()
  if (!text) return allowBlank ? null : 'REQUIRED'
  const amount = milli(text)
  if (amount === null) return 'FORMAT'
  if (amount <= 0n) return 'POSITIVE'
  const max = milli(limit)
  if (max !== null && amount > max) return 'LIMIT'
  return null
}
export const quantityMessages = {
  REQUIRED: 'Enter a quantity.',
  FORMAT: 'Use digits with up to three decimal places.',
  POSITIVE: 'Enter a quantity greater than zero.',
  LIMIT: 'This exceeds the quantity available for this line.',
}

// ---- RFQ demand allocation (PO-06) ----
/**
 * Validates a sourcing draft against the loaded approved demand. Each request line can be allocated once (the draft
 * is keyed by materialRequestItemId) and never above its server-reported available quantity.
 */
export function allocationIssues(selected, demandById) {
  const issues = {}
  for (const row of Object.values(selected)) {
    const known = demandById[row.materialRequestItemId]
    const limit = known?.availableQuantity ?? row.limit ?? null
    const issue = quantityIssue(row.quantity, limit)
    if (issue) issues[row.materialRequestItemId] = issue
  }
  return issues
}

// ---- Deadlines ----
export const soonWindowHours = 48
export function deadlineState(deadline, now = Date.now()) {
  const time = Date.parse(deadline)
  if (!Number.isFinite(time)) return { state: 'UNKNOWN', hours: null }
  const hours = (time - now) / 3600000
  return { state: hours <= 0 ? 'PASSED' : hours <= soonWindowHours ? 'SOON' : 'OPEN', hours }
}
export const deadlineTone = { PASSED: 'error', SOON: 'warning', OPEN: 'success', UNKNOWN: 'neutral' }
export function remainingLabel(hours) {
  if (hours === null || hours <= 0) return null
  if (hours < 1) return { key: 'Less than 1 hour left', params: {} }
  if (hours < 48) return { key: '{count} hours left', params: { count: Math.floor(hours) } }
  return { key: '{count} days left', params: { count: Math.floor(hours / 24) } }
}
export const byDeadline = rows => [...rows].sort((a, b) => Date.parse(a.submissionDeadline) - Date.parse(b.submissionDeadline))

// ---- Commercial previews (exact; the server computes the authoritative totals) ----
/** Exact line amount for quantity × unit price, matching the server's untruncated scale-7 product. */
export const lineAmount = (quantity, unitPrice) => isQuantity(quantity) && isPrice(unitPrice) ? multiplyDecimal(quantity, unitPrice) : null
export function previewTotal(lines) {
  const amounts = lines.map(line => lineAmount(line.quantity, line.unitPrice))
  return amounts.length && amounts.every(Boolean) ? sumDecimals(amounts) : null
}

/** Validates a purchase-order selection: quantities within both the offered and remaining RFQ quantity. */
export function orderSelection(offer, values, remainingByLine) {
  const items = []; const issues = {}
  for (const item of offer.items) {
    const text = (values[item.quotationItemId] ?? '').trim()
    if (!text) continue
    const remaining = remainingByLine[item.rfqItemId] ?? '0'
    const limit = minQuantity(item.offeredQuantity, remaining)
    const issue = quantityIssue(text, limit)
    if (issue) issues[item.quotationItemId] = issue
    else items.push({ quotationItemId: item.quotationItemId, orderedQuantity: text, unitPrice: item.unitPrice })
  }
  return { items, issues, total: Object.keys(issues).length ? null : previewTotal(items.map(row => ({ quantity: row.orderedQuantity, unitPrice: row.unitPrice }))) }
}

/** Validates a supplier quotation draft: offered quantity within the RFQ quantity, unit price ≤ 4 decimals, whole days. */
export function quotationLines(items, chosen) {
  const lines = []; const issues = {}
  for (const item of items) {
    const line = chosen[item.rfqItemId]
    if (!line) continue
    const quantity = quantityIssue(line.offeredQuantity, item.requestedQuantity)
    const price = !line.unitPrice.trim() ? 'REQUIRED' : isPrice(line.unitPrice.trim()) ? null : 'PRICE'
    const days = line.days.trim() && (!daysPattern.test(line.days.trim()) || Number(line.days) > 2147483647) ? 'DAYS' : null
    if (quantity || price || days) issues[item.rfqItemId] = quantity ?? price ?? days
    else lines.push({ rfqItemId: item.rfqItemId, offeredQuantity: line.offeredQuantity.trim(), unitPrice: line.unitPrice.trim(),
      estimatedDeliveryDays: line.days.trim() === '' ? null : Number(line.days) })
  }
  const total = Object.keys(issues).length ? null : previewTotal(lines.map(row => ({ quantity: row.offeredQuantity, unitPrice: row.unitPrice })))
  return { lines, issues, total }
}
export const lineMessages = { ...quantityMessages, PRICE: 'Use a unit price with up to four decimal places.', DAYS: 'Use whole days (0 or more).' }

// ---- Shipments (SU-07) ----
/** A line is shippable only while the server reports a positive availableToShip quantity. */
export const canShip = line => (milli(line.availableToShip) ?? 0n) > 0n
export function shipmentSelection(lines, values) {
  const items = []; const issues = {}
  for (const line of lines) {
    const text = (values[line.purchaseOrderItemId] ?? '').trim()
    if (!text) continue
    if (!canShip(line)) { issues[line.purchaseOrderItemId] = 'LIMIT'; continue }
    const issue = quantityIssue(text, line.availableToShip)
    if (issue) issues[line.purchaseOrderItemId] = issue
    else items.push({ purchaseOrderItemId: line.purchaseOrderItemId, shippedQuantity: text })
  }
  return { items, issues }
}

/** Share (0–100, rounded down) of `part` in `whole` for display bars; zero when either value is unusable. */
export function share(part, whole) {
  const a = milli(part); const b = milli(whole)
  if (a === null || b === null || b <= 0n) return 0
  return Number((a > b ? b : a) * 100n / b)
}

// ---- Status vocabularies (labels are translated at render) ----
export const rfqLabels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled' }
export const rfqTones = { DRAFT: 'neutral', ISSUED: 'success', CANCELLED: 'error' }
export const invitationLabels = { PENDING: 'Pending (draft)', INVITED: 'Invited', REVOKED: 'Revoked' }
export const invitationTones = { PENDING: 'neutral', INVITED: 'info', REVOKED: 'error' }
export const shipmentLabels = { PREPARING: 'Preparing', DISPATCHED: 'Dispatched', DELIVERED: 'Delivered' }
export const shipmentTones = { PREPARING: 'neutral', DISPATCHED: 'warning', DELIVERED: 'success' }
export const availabilityTones = { AVAILABLE: 'success', UNAVAILABLE: 'error', UNSPECIFIED: 'neutral' }
export const discrepancyLabels = { SHORTAGE: 'Shortage', EXCESS: 'Excess', DAMAGED: 'Damaged', INCORRECT: 'Incorrect material', QUALITY: 'Quality issue', REJECTED: 'Rejected' }

/** Groups RFQs of one page by status, keeping the server order inside each column. */
export function boardColumns(rows) {
  return ['DRAFT', 'ISSUED', 'CANCELLED'].map(status => [status, rows.filter(row => row.status === status)])
}
