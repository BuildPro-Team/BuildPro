// Pure Site Engineer presentation and validation helpers. They reshape API values and mirror server rules for early
// feedback; the server remains authoritative for every permission, lifecycle rule and quantity check.
import { selectionQuantity } from '../purchase-orders/purchaseOrderApi.js'
import { materialImageKey } from '../../components/materialImagery.js'

const operationalRoles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SUPPLIER']
/** Site-Engineer-only sessions get the Site Engineer workspace; mixed-role sessions keep the shared screens. */
export const isEngineerExperience = user => Boolean(user?.organizationId && user.roles?.includes('SITE_ENGINEER')
  && !user.roles.some(role => operationalRoles.includes(role)))

/** Calendar date (YYYY-MM-DD) in UTC, matching the server's date-only overdue rule. */
export const utcToday = (now = new Date()) => now.toISOString().slice(0, 10)
export const isOverdue = (task, today) => task.status !== 'COMPLETED' && Boolean(task.dueDate) && task.dueDate < today
const sameUser = (left, right) => Boolean(left && right) && left.toLowerCase() === right.toLowerCase()
export const isMine = (task, userId) => sameUser(task.assignedToUserId, userId)

// ---- Tasks ----
/** Actionable tasks first: the viewer can operate them and they are unfinished; overdue and earliest due lead. */
export function executionFocus(tasks, userId, today) {
  const rank = task => (isOverdue(task, today) ? 0 : 1) * 10 + (task.status === 'IN_PROGRESS' ? 0 : 1)
  return tasks.filter(task => task.canOperate && task.status !== 'COMPLETED' && isMine(task, userId))
    .sort((a, b) => rank(a) - rank(b) || (a.dueDate ?? '9999').localeCompare(b.dueDate ?? '9999') || a.title.localeCompare(b.title))
}
export function taskScope(tasks, scope, userId) {
  return scope === 'MINE' ? tasks.filter(task => isMine(task, userId)) : tasks
}

// ---- Material Requests ----
export const editableStatuses = ['DRAFT', 'MODIFICATION_REQUESTED']
export const isOwner = (request, userId) => sameUser(request.requestedByUserId, userId)
/**
 * Workspace sections. PEER_RETURNED is a presentation category only (another engineer's returned request);
 * the persisted status stays MODIFICATION_REQUESTED.
 */
export function requestSections(rows, userId) {
  const attention = rows.filter(row => row.status === 'MODIFICATION_REQUESTED' && isOwner(row, userId))
  const preparation = rows.filter(row => row.status === 'DRAFT' && isOwner(row, userId))
  const archive = rows.filter(row => !attention.includes(row) && !preparation.includes(row))
    .map(row => ({ ...row, category: row.status === 'MODIFICATION_REQUESTED' ? 'PEER_RETURNED' : row.status === 'DRAFT' ? 'PEER_DRAFT' : row.status }))
  return { attention, preparation, archive }
}
export function archiveCounts(archive) {
  const counts = { ALL: archive.length }
  for (const row of archive) counts[row.category] = (counts[row.category] ?? 0) + 1
  return counts
}

// ---- Shipments ----
export function shipmentGroups(rows) {
  return {
    pending: rows.filter(row => row.status === 'DELIVERED' && row.confirmedCount < row.itemCount),
    complete: rows.filter(row => row.status === 'DELIVERED' && row.confirmedCount >= row.itemCount),
    upcoming: rows.filter(row => row.status !== 'DELIVERED'),
  }
}

// ---- Exact quantities in thousandths (the shared 15.3 decimal grammar) ----
export const toMilli = value => typeof value === 'string' ? selectionQuantity(value.trim()) : null
export function fromMilli(value) {
  const negative = value < 0n; const digits = (negative ? -value : value).toString().padStart(4, '0')
  const fraction = digits.slice(-3).replace(/0+$/u, '')
  return (negative ? '-' : '') + digits.slice(0, -3) + (fraction ? '.' + fraction : '')
}
const min = (...values) => values.reduce((low, value) => value < low ? value : low)

export const manualDiscrepancyTypes = ['DAMAGED', 'INCORRECT', 'QUALITY', 'REJECTED']
/**
 * Mirrors the server receipt rule (ReceivingTerms.Parse): accepted ≤ min(received, shipped, remaining order);
 * manual discrepancies explain exactly min(received, shipped) − accepted; shortage/excess are derived, not entered.
 * `remaining` is the PO line's remaining demand; zero is a valid value and is never replaced by the shipped quantity.
 */
export function evaluateReceipt({ shipped, remaining, received, accepted, manual = [] }) {
  const errors = []
  const ship = toMilli(shipped); const open = toMilli(remaining)
  const actual = toMilli(received); const kept = toMilli(accepted)
  if (ship === null || open === null) return { ready: false, errors: ['The shipment line could not be verified. Reload the shipment.'] }
  if (actual === null) errors.push('Enter the physically received quantity (0 or more, up to 3 decimals).')
  if (kept === null) errors.push('Enter the accepted quantity (0 or more, up to 3 decimals).')
  const types = new Set(); let manualTotal = 0n
  if (manual.length > manualDiscrepancyTypes.length) errors.push('Report each discrepancy type at most once.')
  for (const entry of manual) {
    const amount = toMilli(entry.quantity)
    if (!manualDiscrepancyTypes.includes(entry.type) || types.has(entry.type)) errors.push('Report each discrepancy type at most once.')
    types.add(entry.type)
    if (amount === null || amount <= 0n) errors.push('Each discrepancy needs a positive quantity with up to 3 decimals.')
    else manualTotal += amount
    if ((entry.description ?? '').length > 2000) errors.push('Discrepancy notes are limited to 2,000 characters.')
  }
  if (actual === null || kept === null) return { ready: false, errors: [...new Set(errors)], acceptCap: fromMilli(min(ship, open)) }
  const cap = min(actual, ship, open)
  if (kept > cap) errors.push(kept > open ? 'Accepted quantity cannot exceed the remaining order quantity.' : 'Accepted quantity cannot exceed what was received and shipped.')
  const unaccepted = min(actual, ship) - kept
  if (kept <= cap && manualTotal !== unaccepted) errors.push('Discrepancy quantities must explain exactly the unaccepted quantity.')
  return {
    ready: errors.length === 0, errors: [...new Set(errors)],
    acceptCap: fromMilli(cap), unaccepted: fromMilli(unaccepted > 0n ? unaccepted : 0n), manualTotal: fromMilli(manualTotal),
    shortage: actual < ship ? fromMilli(ship - actual) : null, excess: actual > ship ? fromMilli(actual - ship) : null,
  }
}

// ---- Request builder ----
export function requestDraftLine(item) {
  return { key: item.materialRequestItemId, itemId: item.materialRequestItemId, materialId: item.materialId,
    materialName: item.materialName, unit: item.unit, category: null, quantity: item.requestedQuantity, specification: item.specification ?? '' }
}

function lineChanges(line, item) {
  const changes = {}
  if (toMilli(line.quantity) === null || toMilli(line.quantity) !== toMilli(item.requestedQuantity)) changes.requestedQuantity = line.quantity.trim()
  if ((line.specification.trim() || null) !== (item.specification ?? null)) changes.specification = line.specification.trim() || null
  return changes
}

export function rebaseRequestDraft(previous, latest, draft) {
  const baseline = new Map(previous.items.map(item => [item.materialId, item]))
  const remote = new Map(latest.items.map(item => [item.materialId, item]))
  const lines = []
  for (const line of draft.lines) {
    const saved = baseline.get(line.materialId)
    const current = remote.get(line.materialId)
    const changes = saved ? lineChanges(line, saved) : { requestedQuantity: line.quantity, specification: line.specification }
    if (current) {
      lines.push({ ...line, itemId: current.materialRequestItemId, quantity: changes.requestedQuantity ?? current.requestedQuantity,
        specification: 'specification' in changes ? changes.specification ?? '' : current.specification ?? '' })
      remote.delete(line.materialId)
    } else if (Object.keys(changes).length) {
      lines.push({ ...line, itemId: null })
    }
  }
  for (const item of remote.values()) if (!baseline.has(item.materialId)) lines.push(requestDraftLine(item))
  return { lines,
    requiredDate: draft.requiredDate === (previous.requiredDate ?? '') ? latest.requiredDate ?? '' : draft.requiredDate,
    taskId: latest.status !== 'DRAFT' || draft.taskId === (previous.taskId ?? '') ? latest.taskId ?? '' : draft.taskId }
}

/** Lines whose material duplicates an earlier line (each material may appear once per request). */
export const duplicateMaterials = lines => lines.filter((line, index) => lines.findIndex(other => other.materialId === line.materialId) !== index).map(line => line.materialId)
/**
 * Ordered persistence steps that turn the saved request into the local draft: removals, then changed lines,
 * then additions, then header fields. Each step runs with the latest ETag returned by the previous one.
 */
export function builderPlan(saved, draft) {
  const steps = []
  const savedItems = saved?.items ?? []
  for (const item of savedItems) if (!draft.lines.some(line => line.itemId === item.materialRequestItemId)) steps.push({ kind: 'remove', item })
  for (const line of draft.lines.filter(entry => entry.itemId)) {
    const item = savedItems.find(entry => entry.materialRequestItemId === line.itemId)
    if (!item) continue
    const changes = lineChanges(line, item)
    if (Object.keys(changes).length) steps.push({ kind: 'change', line, changes })
  }
  for (const line of draft.lines.filter(entry => !entry.itemId)) steps.push({ kind: 'add', line })
  if (saved && (draft.requiredDate || null) !== (saved.requiredDate ?? null)) steps.push({ kind: 'date' })
  if (saved && saved.status === 'DRAFT' && (draft.taskId || null) !== (saved.taskId ?? null)) steps.push({ kind: 'task' })
  return steps
}

// ---- Visual assets ----
// Local illustrative imagery chosen by material category or name keywords. Material photographs come from the shared
// procurement resolver (components/materialImagery.js); drawings and the remaining trades keep their earlier scenes.
// Unknown materials get a typographic plate rather than a misleading photograph. Images never claim to show the
// actual material, site or delivery.
const visualRules = [
  [/blueprint|plan|drawing|design/i, { set: 'photo', name: 'roleSiteEngineer' }],
  [/pipe|plumb|electric|cable|conduit|wire|tile|paint/i, { set: 'photo', name: 'roleProcurement' }],
]
export function materialVisual(...hints) {
  const text = hints.filter(Boolean).join(' ')
  if (visualRules[0][0].test(text)) return visualRules[0][1]
  const photo = materialImageKey(...hints)
  if (photo) return { set: 'material', name: photo }
  return visualRules.find(([pattern]) => pattern.test(text))?.[1] ?? null
}
