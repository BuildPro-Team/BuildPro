import { strongEtag } from '../project-management/projectValidation.js'
import { datePattern, quantityPattern, requestIdPattern, specificationError, statuses } from './materialRequestValidation.js'

export class MaterialRequestError extends Error {
  constructor(status = 0, code = 'NETWORK', fields = []) {
    super(materialRequestMessage(status, code)); this.name = 'MaterialRequestError'; this.status = status; this.code = code; this.fields = fields
  }
}
export function materialRequestMessage(status, code) {
  if (code === 'AUTH_CSRF_INVALID') return 'The security check expired. Review your changes and submit again.'
  if (code === 'INVALID_RESPONSE') return 'The server response could not be verified. Reload the latest data before another action.'
  if (status === 401) return 'Your session has ended. Sign in again.'
  if (status === 403) return 'You can view this request but cannot change it.'
  if (status === 404) return 'This Material Request, item or Project is unavailable or outside your access.'
  if (status === 412 || status === 428 || code === 'MATERIAL_REQUEST_VERSION_CONFLICT') return 'This request changed. The latest version is being loaded; review your input and try again.'
  if (code === 'MATERIAL_REQUEST_ITEM_EXISTS') return 'This Material is already in the request. Change the existing line instead.'
  if (code === 'MATERIAL_REQUEST_EMPTY') return 'Add at least one item before submitting.'
  if (status === 409) return 'This request or its Project can no longer be edited. Reload the latest details.'
  if (status === 422) return 'Check the highlighted fields and try again.'
  if (status === 400) return 'The request could not be accepted. Check your input or reload the page.'
  if (status === 413) return 'The request is too large. Use a shorter specification.'
  if (status === 503) return 'Material Requests are temporarily unavailable. Your session has been kept. Try again when connected.'
  return 'We couldn’t confirm the result. Reload the latest data before trying another action; a submitted change may have completed.'
}

const invalid = () => { throw new MaterialRequestError(503, 'INVALID_RESPONSE') }
const uuid = value => { if (typeof value !== 'string' || !requestIdPattern.test(value)) invalid(); return value.toLowerCase() }
const text = value => { if (typeof value !== 'string') invalid(); return value }
const nullableText = value => { if (value !== null && typeof value !== 'string') invalid(); return value }
const instant = value => { if (typeof value !== 'string' || !Number.isFinite(Date.parse(value))) invalid(); return value }
const status = value => { if (!statuses.includes(value)) invalid(); return value }
const day = value => { if (value !== null && (typeof value !== 'string' || !datePattern.test(value))) invalid(); return value }
const count = value => { if (!Number.isSafeInteger(value) || value < 0) invalid(); return value }

function item(value) {
  if (!value || typeof value.requestedQuantity !== 'string' || !quantityPattern.test(value.requestedQuantity)) invalid()
  return { materialRequestItemId: uuid(value.materialRequestItemId), materialId: uuid(value.materialId), materialName: text(value.materialName), requestedQuantity: value.requestedQuantity, unit: text(value.unit), specification: nullableText(value.specification) }
}
function header(value) {
  if (!value) invalid()
  return { materialRequestId: uuid(value.materialRequestId), projectId: uuid(value.projectId), requestedByUserId: uuid(value.requestedByUserId), requestedByName: text(value.requestedByName), status: status(value.status), requiredDate: day(value.requiredDate ?? null), createdAt: instant(value.createdAt), taskId: value.taskId == null ? null : uuid(value.taskId) }
}
function detail(value) {
  if (!Array.isArray(value?.items)) invalid()
  const items = value.items.map(item)
  if (new Set(items.map(line => line.materialId)).size !== items.length) invalid()
  return { ...header(value), items }
}
function summary(value) { return { ...header(value), itemCount: count(value?.itemCount) } }
function page(value, parse = summary) {
  const meta = value?.page
  if (!Array.isArray(value?.data) || !meta || ![meta.number, meta.size, meta.totalItems, meta.totalPages].every(Number.isSafeInteger)
    || meta.number < 1 || meta.size < 1 || meta.size > 100 || meta.totalItems < 0 || meta.totalPages < 0 || value.data.length > meta.size) invalid()
  return { data: value.data.map(parse), page: { number: meta.number, size: meta.size, totalItems: meta.totalItems, totalPages: meta.totalPages } }
}
function material(value) {
  if (!value) invalid()
  return { materialId: uuid(value.materialId), name: text(value.name), defaultUnit: text(value.defaultUnit), materialCategoryName: text(value.materialCategoryName) }
}

function materialRequestTransport(authenticatedRequest) {
  const id = value => { if (typeof value !== 'string' || !requestIdPattern.test(value)) throw new MaterialRequestError(400, 'MATERIAL_REQUEST_INVALID_REQUEST'); return value.toLowerCase() }
  const tag = etag => { if (!strongEtag(etag, 'mr-v1')) throw new MaterialRequestError(428, 'MATERIAL_REQUEST_PRECONDITION_REQUIRED'); return etag }
  async function call(path, options) {
    try { return await authenticatedRequest(path, options) }
    catch (error) { if (error.name === 'AbortError') throw error; throw new MaterialRequestError(error.status, error.code, error.fields ?? []) }
  }
  function versioned(response, expected = {}) {
    if (!strongEtag(response.etag, 'mr-v1')) invalid()
    const value = detail(response.data)
    if (expected.requestId && value.materialRequestId !== id(expected.requestId)) invalid()
    if (expected.projectId && value.projectId !== id(expected.projectId)) invalid()
    return { request: value, etag: response.etag }
  }
  const write = async (path, method, body, etag, signal, expected) =>
    versioned(await call(path, { method, ...(body === undefined ? {} : { body }), ifMatch: tag(etag), signal }), expected)
  const readDetail = async (requestId, signal) => versioned(await call('/material-requests/' + id(requestId), { signal }), { requestId })
  return { id, call, versioned, write, readDetail }
}

export function createMaterialRequestApi(authenticatedRequest) {
  const { id, call, versioned, write, readDetail } = materialRequestTransport(authenticatedRequest)
  return {
    async list(projectId, values = {}, signal) {
      const params = new URLSearchParams({ page: String(values.page ?? 1), pageSize: String(values.pageSize ?? 25) })
      if (values.status) { if (!statuses.includes(values.status)) throw new MaterialRequestError(400, 'MATERIAL_REQUEST_INVALID_REQUEST'); params.set('status', values.status) }
      const result = page((await call(`/projects/${id(projectId)}/material-requests?${params}`, { signal })).data)
      if (result.data.some(row => row.projectId !== id(projectId) || (values.status && row.status !== values.status))) invalid()
      return result
    },
    detail: readDetail,
    async create(projectId, requiredDate, signal, taskId) {
      return versioned(await call(`/projects/${id(projectId)}/material-requests`, { method: 'POST', body: { requiredDate: requiredDate || null, ...(taskId ? { taskId: id(taskId) } : {}) }, signal }), { projectId })
    },
    async updateRequiredDate(requestId, requiredDate, etag, signal) { return write('/material-requests/' + id(requestId), 'PATCH', { requiredDate: requiredDate || null }, etag, signal, { requestId }) },
    async updateTask(requestId, taskId, etag, signal) {
      return write('/material-requests/' + id(requestId), 'PATCH', { taskId: taskId ? id(taskId) : null }, etag, signal, { requestId })
    },
    async addItem(requestId, { materialId, requestedQuantity, specification }, etag, signal) {
      return write(`/material-requests/${id(requestId)}/items`, 'POST', { materialId: id(materialId), requestedQuantity, specification: specification ?? null }, etag, signal, { requestId })
    },
    async changeItem(requestId, itemId, changes, etag, signal) {
      const body = {}
      if (Object.hasOwn(changes, 'requestedQuantity')) body.requestedQuantity = changes.requestedQuantity
      if (Object.hasOwn(changes, 'specification')) body.specification = changes.specification
      return write('/material-request-items/' + id(itemId), 'PATCH', body, etag, signal, { requestId })
    },
    async removeItem(requestId, itemId, etag, signal) { return write('/material-request-items/' + id(itemId), 'DELETE', undefined, etag, signal, { requestId }) },
    async submit(requestId, etag, signal) { return write(`/material-requests/${id(requestId)}/submit`, 'POST', undefined, etag, signal, { requestId }) },
    async materials(search, signal) {
      const params = new URLSearchParams({ page: '1', pageSize: '25', sort: 'name', direction: 'asc' })
      if (search) params.set('search', search)
      const response = (await call('/materials?' + params, { signal })).data
      if (!Array.isArray(response?.data)) invalid()
      return response.data.map(material)
    },
  }
}

const decisionStates = new Map([
  ['approve', 'APPROVED'], ['reject', 'REJECTED'], ['request-modification', 'MODIFICATION_REQUESTED'],
])
const utcTimestamp = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/u

function decisionRow(value) {
  if (!value || ![...decisionStates.values()].includes(value.decision) || typeof value.decidedAt !== 'string' || !utcTimestamp.test(value.decidedAt)) invalid()
  const decidedAt = instant(value.decidedAt)
  if (decidedAt.startsWith('0000') || new Date(decidedAt).toISOString().slice(0, 19) !== decidedAt.slice(0, 19)) invalid()
  const comments = nullableText(value.comments)
  if (specificationError(comments)) invalid()
  return {
    materialRequestDecisionId: uuid(value.materialRequestDecisionId),
    materialRequestId: uuid(value.materialRequestId),
    decidedByUserId: uuid(value.decidedByUserId),
    decision: value.decision,
    comments,
    decidedAt,
  }
}

export function createMaterialRequestApprovalApi(authenticatedRequest) {
  const { id, call, write, readDetail } = materialRequestTransport(authenticatedRequest)
  return {
    detail: readDetail,
    async decide(requestId, action, comments, etag, signal) {
      const expected = decisionStates.get(action)
      if (!expected || (comments != null && typeof comments !== 'string')) throw new MaterialRequestError(400, 'MATERIAL_REQUEST_INVALID_REQUEST')
      const result = await write(`/material-requests/${id(requestId)}/${action}`, 'POST', { comments: comments ?? null }, etag, signal, { requestId })
      if (result.request.status !== expected || result.etag === etag) invalid()
      return result
    },
    async history(requestId, { page: number = 1, pageSize: size = 25 } = {}, signal) {
      if (!Number.isSafeInteger(number) || !Number.isSafeInteger(size) || number < 1 || number > 2147483647 || size < 1 || size > 100 || (number - 1) * size > 2147483647)
        throw new MaterialRequestError(400, 'MATERIAL_REQUEST_INVALID_REQUEST')
      const offset = (number - 1) * size
      const resource = id(requestId)
      const query = new URLSearchParams({ page: number, pageSize: size })
      const result = page((await call(`/material-requests/${resource}/decisions?${query}`, { signal })).data, decisionRow)
      const meta = result.page
      if (meta.number !== number || meta.size !== size || meta.totalPages !== Math.ceil(meta.totalItems / size)
        || result.data.length !== Math.min(size, Math.max(0, meta.totalItems - offset))
        || new Set(result.data.map(row => row.materialRequestDecisionId)).size !== result.data.length
        || result.data.some(row => row.materialRequestId !== resource)) invalid()
      return result
    },
  }
}
