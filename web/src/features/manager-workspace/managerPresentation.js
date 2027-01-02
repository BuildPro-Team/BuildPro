// Pure presentation helpers for the Manager Architectural & Signature workspaces.
// They only reshape values the API returned; they never invent quantities, prices, counts or states.

export const managerRoles = ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER']

/**
 * The Manager experience applies to Manager-only sessions. When a person also holds an operational role
 * (Procurement Officer, Site Engineer or Supplier) the existing screens stay in place, so that role's
 * actions (issuing orders, receiving deliveries, managing the catalog) are never hidden behind oversight views.
 */
export const isManager = user => Boolean(user?.organizationId && user.roles?.includes('MANAGER'))
export const isManagerOversight = user => isManager(user) && !user.roles.some(role => ['PROCUREMENT_OFFICER', 'SITE_ENGINEER', 'SUPPLIER'].includes(role))

export const initials = name => (name ?? '').trim().split(/\s+/u).filter(Boolean).slice(0, 2)
  .map(part => [...part][0].toUpperCase()).join('') || '·'

/** Role counts for a member page; members with several buyer roles count once per role. */
export function roleDistribution(members) {
  const counts = Object.fromEntries(managerRoles.map(role => [role, 0]))
  for (const member of members) for (const role of member.buyerRoles) if (Object.hasOwn(counts, role)) counts[role] += 1
  return counts
}

export function filterMembers(members, { role = 'ALL', search = '' } = {}) {
  const query = search.trim().toLocaleLowerCase()
  return members.filter(member => (role === 'ALL' || member.buyerRoles.includes(role)) &&
    (!query || member.fullName.toLocaleLowerCase().includes(query) || member.userId.includes(query)))
}

/** Today's calendar date (YYYY-MM-DD) in the viewer's time zone, matching date-only API values. */
export function localToday(now = new Date()) {
  const pad = value => String(value).padStart(2, '0')
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}
export const isOverdue = (task, today) => task.status !== 'COMPLETED' && Boolean(task.dueDate) && task.dueDate < today

export const taskColumns = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED']
export function filterTasks(tasks, engineer) {
  if (engineer === 'ALL') return tasks
  if (engineer === 'UNASSIGNED') return tasks.filter(task => !task.assignedToUserId)
  return tasks.filter(task => task.assignedToUserId === engineer)
}
export function groupTasks(tasks) {
  const groups = Object.fromEntries(taskColumns.map(status => [status, []]))
  for (const task of tasks) groups[task.status]?.push(task)
  return groups
}

// ---- Exact decimal arithmetic for API decimal strings (quantities, prices, totals). ----
const decimalPattern = /^-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?$/u

export function parseDecimal(value) {
  if (typeof value !== 'string' || !decimalPattern.test(value)) return null
  const negative = value.startsWith('-')
  const [whole, fraction = ''] = (negative ? value.slice(1) : value).split('.')
  const units = BigInt(whole + fraction)
  return { units: negative ? -units : units, scale: fraction.length }
}
const align = (value, scale) => value.units * 10n ** BigInt(scale - value.scale)
export function compareDecimal(left, right) {
  const a = parseDecimal(left); const b = parseDecimal(right)
  if (!a || !b) return null
  const scale = Math.max(a.scale, b.scale)
  const difference = align(a, scale) - align(b, scale)
  return difference === 0n ? 0 : difference > 0n ? 1 : -1
}
export function multiplyDecimal(left, right) {
  const a = parseDecimal(left); const b = parseDecimal(right)
  if (!a || !b) return null
  return toDecimalString({ units: a.units * b.units, scale: a.scale + b.scale })
}
export function sumDecimals(values) {
  const parsed = values.map(parseDecimal)
  if (parsed.some(value => !value)) return null
  const scale = Math.max(0, ...parsed.map(value => value.scale))
  return toDecimalString({ units: parsed.reduce((total, value) => total + align(value, scale), 0n), scale })
}
function toDecimalString({ units, scale }) {
  const negative = units < 0n
  const digits = (negative ? -units : units).toString().padStart(scale + 1, '0')
  const whole = scale ? digits.slice(0, -scale) : digits
  const fraction = scale ? digits.slice(-scale).replace(/0+$/u, '') : ''
  return (negative ? '-' : '') + whole + (fraction ? '.' + fraction : '')
}

/** Group an exact decimal string for display, keeping every significant digit (at least `minFraction`). */
export function formatDecimal(value, { locale = 'en', minFraction = 0 } = {}) {
  const parsed = parseDecimal(value)
  if (!parsed) return value ?? '—'
  const [whole, fraction = ''] = toDecimalString(parsed).replace(/^-/u, '').split('.')
  const parts = new Intl.NumberFormat(locale).formatToParts(1234.5)
  const group = parts.find(part => part.type === 'group')?.value ?? ','
  const point = parts.find(part => part.type === 'decimal')?.value ?? '.'
  const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/gu, group)
  const digits = fraction.padEnd(minFraction, '0')
  return (parsed.units < 0n ? '-' : '') + grouped + (digits ? point + digits : '')
}
export const formatMoney = (value, currency, locale) => value == null ? '—' : `${currency} ${formatDecimal(value, { locale, minFraction: 2 })}`

// ---- Commercial coverage (quotation comparison) ----
/** Coverage of one offered line against a demand quantity: none, partial or full. */
export function lineCoverage(offeredQuantity, demandQuantity) {
  if (offeredQuantity == null) return 'none'
  const comparison = compareDecimal(offeredQuantity, demandQuantity)
  if (comparison === null) return 'none'
  return comparison >= 0 ? 'full' : 'partial'
}

/**
 * Scope of an offer against the RFQ lines it answers. An offer is full-scope only when it quotes every RFQ line
 * at no less than the requested quantity; anything else is a partial offer and is never ranked as equivalent.
 */
export function offerScope(offer, demand) {
  const quoted = demand.filter(line => offer.items.some(item => item.rfqItemId === line.rfqItemId))
  const full = demand.length > 0 && demand.every(line => {
    const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
    return item && lineCoverage(item.offeredQuantity, line.requestedQuantity) === 'full'
  })
  return { full, quotedLines: quoted.length, totalLines: demand.length }
}
export function offerTotal(items) {
  const totals = items.map(item => multiplyDecimal(item.offeredQuantity, item.unitPrice))
  return totals.some(total => total === null) ? null : sumDecimals(totals)
}
export function averageLeadDays(items) {
  const days = items.map(item => item.estimatedDeliveryDays).filter(Number.isInteger)
  return days.length ? Math.round(days.reduce((total, value) => total + value, 0) / days.length * 10) / 10 : null
}

// ---- Fulfillment ----
/** Order fulfillment derived from accepted quantities; independent from the persisted PO status. */
export function derivedFulfillment(lines) {
  if (!lines?.length) return 'UNKNOWN'
  const accepted = lines.map(line => compareDecimal(line.acceptedQuantity, line.orderedQuantity))
  if (accepted.some(value => value === null)) return 'UNKNOWN'
  if (accepted.every(value => value >= 0)) return 'FULFILLED'
  if (lines.some(line => compareDecimal(line.acceptedQuantity, '0') > 0)) return 'PARTIAL'
  return 'AWAITING'
}
/** Percentage (0–100) of `part` within `whole` for a bar; display only, rounded down. */
export function percentOf(part, whole) {
  const a = parseDecimal(part); const b = parseDecimal(whole)
  if (!a || !b || b.units <= 0n) return 0
  const scale = Math.max(a.scale, b.scale)
  const value = Number(align(a, scale) * 100n / align(b, scale))
  return Math.max(0, Math.min(100, value))
}

// ---- Communication ----
export const contextOrder = ['PROJECT', 'RFQ', 'PO', 'DELIVERY']
export function groupConversations(rows) {
  return contextOrder.map(type => [type, rows.filter(row => row.context.contextType === type)]).filter(([, items]) => items.length)
}
export function searchConversations(rows, query) {
  const needle = query.trim().toLocaleLowerCase()
  if (!needle) return rows
  return rows.filter(row => row.context.title.toLocaleLowerCase().includes(needle) ||
    row.participants.some(person => person.fullName.toLocaleLowerCase().includes(needle)))
}

/** Calendar bucket of an instant relative to `now`, in the viewer's time zone. */
export function dayBucket(instant, now = new Date()) {
  const date = new Date(instant)
  const start = value => new Date(value.getFullYear(), value.getMonth(), value.getDate()).getTime()
  const days = Math.round((start(now) - start(date)) / 86400000)
  if (days <= 0) return 'TODAY'
  if (days === 1) return 'YESTERDAY'
  if (days < 7) return 'THIS_WEEK'
  return 'EARLIER'
}
export function groupByDay(rows, field, now) {
  const order = ['TODAY', 'YESTERDAY', 'THIS_WEEK', 'EARLIER']
  return order.map(bucket => [bucket, rows.filter(row => dayBucket(row[field], now) === bucket)]).filter(([, items]) => items.length)
}

/** Split a history page (newest first) into chronological message groups by calendar date. */
export function chronologicalDays(messages) {
  const ordered = [...messages].sort((a, b) => Date.parse(a.sentAt) - Date.parse(b.sentAt))
  const days = []
  for (const message of ordered) {
    const key = localToday(new Date(message.sentAt))
    if (days.at(-1)?.key !== key) days.push({ key, messages: [] })
    days.at(-1).messages.push(message)
  }
  return days
}

/** Recipient selection rule from the messaging contract: at most 7 others, and at most one supplier organization. */
export function canSelectRecipient(selected, candidate, limit = 7) {
  if (selected.some(person => person.userId === candidate.userId)) return true
  if (selected.length >= limit) return false
  const supplier = selected.find(person => person.supplierOrganizationId)?.supplierOrganizationId
  return !(supplier && candidate.supplierOrganizationId && candidate.supplierOrganizationId !== supplier)
}

/** Window event raised after a notification read-state change so the top-bar unread indicator re-reads its count. */
export const notificationsChanged = 'buildpro:notifications-changed'
