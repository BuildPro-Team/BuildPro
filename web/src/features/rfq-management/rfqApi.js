import { projectIdPattern } from '../project-management/projectValidation.js'

const revisionPattern = /^"rfq-v1\.[a-f0-9]{64}"$/u
const statuses = new Set(['DRAFT', 'ISSUED', 'CANCELLED'])
const fields = ['title', 'currencyCode', 'submissionDeadline', 'sources', 'supplierIds']

export class RfqFailure extends Error {
  constructor(status, code, fieldErrors = []) {
    super(message(status, code, fieldErrors))
    this.status = status
    this.code = code
    this.fields = fieldErrors
  }
}

function message(status, code, fieldErrors) {
  if (code === 'RFQ_ALLOCATION_CONFLICT') return 'Another RFQ has already claimed some of this demand. Review the available quantities before issuing again.'
  if (code === 'RFQ_DEADLINE_PASSED') return 'The response deadline has passed. Edit the draft to choose a future deadline.'
  if (code === 'RFQ_SUPPLIER_INACTIVE') return 'An invited supplier is no longer active. Update the draft’s supplier selection.'
  if (code === 'RFQ_INCOMPLETE') return 'Add approved demand and select at least one supplier before issuing.'
  if (code === 'RFQ_PROJECT_INACTIVE') return 'The Project is completed. Draft creation, editing and issue are unavailable.'
  if (code === 'RFQ_HAS_PURCHASE_ORDERS') return 'This RFQ has a purchase order and cannot be cancelled.'
  if (code === 'RFQ_SOURCE_CONFLICT') return 'The draft sources could not be reconciled. Review the approved demand.'
  if (code === 'AUTH_CSRF_INVALID') return 'The security check expired. Review the draft and try again.'
  if (status === 401) return 'Your session has ended. Sign in again.'
  if (status === 403 || status === 404) return 'This RFQ, invitation or Project is unavailable to your account.'
  if (status === 412 || status === 428) return 'The RFQ has changed. Reload its latest details before retrying.'
  if (status === 409) return 'The RFQ’s current state prevents this action. Reload and review it.'
  if (status === 422 && fieldErrors.includes('sources')) return 'Choose approved lines from this Project and enter quantities within their approved amounts.'
  if (status === 422 && fieldErrors.includes('supplierIds')) return 'Choose active suppliers from the directory.'
  if (status === 422 && fieldErrors.includes('submissionDeadline')) return 'Choose a future response deadline.'
  if (status === 422 && fieldErrors.includes('currencyCode')) return 'Enter a supported ISO 4217 currency code.'
  if (status === 422) return 'Check the draft values and try again.'
  if (status === 503) return 'RFQs are temporarily unavailable. Reload and try again.'
  return 'The request could not be confirmed. Check the latest RFQ details before retrying.'
}

function invalid() { throw new RfqFailure(503, 'INVALID_RESPONSE') }
function id(value) { if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid(); return value.toLowerCase() }
function summary(value) {
  if (!statuses.has(value?.status) || typeof value.title !== 'string' || !/^[A-Z]{3}$/u.test(value.currencyCode) ||
    typeof value.submissionDeadline !== 'string' || !Number.isFinite(Date.parse(value.submissionDeadline))) invalid()
  id(value.rfqId)
  return value
}
function page(value, parse) {
  const meta = value?.page
  if (!Array.isArray(value?.data) || !meta || ![meta.number, meta.size, meta.totalItems, meta.totalPages].every(Number.isSafeInteger) ||
    meta.number < 1 || meta.size < 1 || meta.size > 100 || meta.totalItems < 0 || meta.totalPages < 0 || value.data.length > meta.size) invalid()
  return { data: value.data.map(parse), page: meta }
}

export function createRfqApi(request) {
  const path = rfqId => '/rfqs/' + id(rfqId)
  const projectPath = projectId => '/projects/' + id(projectId)
  async function call(url, options) {
    try { return await request(url, { ...options, problemFields: fields }) }
    catch (error) {
      if (error.name === 'AbortError') throw error
      throw new RfqFailure(error.status, error.code, error.fields)
    }
  }
  async function list(url, number, signal, parse = summary) {
    return page((await call(url + '?page=' + number, { signal })).data, parse)
  }
  function detail(response, expectedId, expectedProject) {
    const value = summary(response?.data)
    if (!revisionPattern.test(response.etag) || !Array.isArray(value.items) ||
      !Array.isArray(value.sources) || !Array.isArray(value.suppliers) || !projectIdPattern.test(value.projectId) ||
      expectedId && value.rfqId !== id(expectedId) || expectedProject && value.projectId !== id(expectedProject) ||
      ['canEdit', 'canIssue', 'canCancel'].some(key => typeof value[key] !== 'boolean')) invalid()
    return { rfq: value, etag: response.etag }
  }
  function condition(etag) {
    if (!revisionPattern.test(etag)) throw new RfqFailure(428, 'RFQ_PRECONDITION_REQUIRED')
    return etag
  }
  return {
    async buyerList(projectId, number, signal) {
      const { data } = await call(projectPath(projectId) + '/rfqs?page=' + number, { signal })
      if (typeof data?.canCreate !== 'boolean') invalid()
      return { ...page(data, summary), canCreate: data.canCreate }
    },
    demand: (projectId, number, signal) => list(projectPath(projectId) + '/rfq-source-items', number, signal, value => {
      id(value?.materialRequestItemId)
      return value
    }),
    buyerDetail: async (rfqId, signal) => detail(await call(path(rfqId), { signal }), rfqId),
    supplierList: (number, signal) => list('/supplier/rfqs', number, signal),
    async supplierDetail(rfqId, signal) {
      const value = summary((await call('/supplier' + path(rfqId), { signal })).data)
      if (value.rfqId !== id(rfqId) || value.status !== 'ISSUED' || !Array.isArray(value.items)) invalid()
      return value
    },
    async create(projectId, body, signal) {
      return detail(await call(projectPath(projectId) + '/rfqs', { method: 'POST', body, signal }), null, projectId)
    },
    async replace(rfqId, body, etag, signal) {
      return detail(await call(path(rfqId), { method: 'PUT', body, ifMatch: condition(etag), signal }), rfqId)
    },
    async transition(rfqId, command, etag, signal) {
      if (command !== 'issue' && command !== 'cancel') invalid()
      return detail(await call(path(rfqId) + '/' + command, { method: 'POST', ifMatch: condition(etag), signal }), rfqId)
    },
  }
}

export function canViewBuyerRfqs(user) {
  return Boolean(user.organizationId && user.roles.some(role => role === 'PROCUREMENT_OFFICER' || role === 'MANAGER'))
}

export function canViewSupplierRfqs(user) {
  return Boolean(user.organizationId && user.roles.includes('SUPPLIER'))
}
