import { projectIdPattern } from '../project-management/projectValidation.js'

const tagPattern = /^"quote-v1\.[0-9a-f]{64}"$/u
const fields = ['currencyCode', 'paymentTerms', 'items']

function description(status, code) {
  if (code === 'AUTH_CSRF_INVALID') return 'The security check expired. Review your changes and try again.'
  if (code === 'QUOTATION_DEADLINE_PASSED') return 'The RFQ deadline has passed.'
  if (code === 'QUOTATION_EMPTY') return 'Offer at least one line before submitting.'
  if (code === 'QUOTATION_IMMUTABLE') return 'Submitted quotations are read-only.'
  if (code === 'QUOTATION_ALREADY_EXISTS') return 'A quotation already exists for this invitation. Reload to open it.'
  if (code === 'QUOTATION_CURRENCY_MISMATCH') return 'Use the currency displayed on the issued RFQ.'
  if (status === 401) return 'Your session has ended. Sign in again.'
  if (status === 403 || status === 404) return 'This quotation or invitation is unavailable to your account.'
  if (status === 412 || status === 428) return 'The quotation changed. Reload its latest terms before retrying.'
  if (status === 422) return 'Check payment terms and offered lines against the RFQ quantities.'
  if (status === 503) return 'Quotations are temporarily unavailable. Reload and try again.'
  return 'The result could not be confirmed. Reload the quotation before another attempt.'
}

export class QuotationFailure extends Error {
  constructor(status, code) {
    super(description(status, code))
    this.status = status
    this.code = code
  }
}

function invalid() { throw new QuotationFailure(503, 'INVALID_RESPONSE') }
function id(value) {
  if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid()
  return value.toLowerCase()
}
function versioned(response, { quotationId, rfqId }) {
  const quotation = response?.data
  if (!tagPattern.test(response?.etag) || !quotation || !Array.isArray(quotation.items) ||
    !['DRAFT', 'SUBMITTED'].includes(quotation.status) || typeof quotation.canEdit !== 'boolean' ||
    typeof quotation.canSubmit !== 'boolean' || quotationId && quotation.quotationId !== id(quotationId) ||
    rfqId && quotation.rfqId !== id(rfqId)) invalid()
  id(quotation.quotationId)
  return { quotation, etag: response.etag }
}
function condition(etag) {
  if (!tagPattern.test(etag)) throw new QuotationFailure(428, 'QUOTATION_PRECONDITION_REQUIRED')
  return etag
}
export function createQuotationApi(request) {
  const invitation = rfqId => '/supplier/rfqs/' + id(rfqId) + '/quotations'
  const supplier = quotationId => '/supplier/quotations/' + id(quotationId)
  async function call(path, options) {
    try { return await request(path, { ...options, problemFields: fields }) }
    catch (error) {
      if (error.name === 'AbortError') throw error
      throw new QuotationFailure(error.status, error.code)
    }
  }
  return {
    async workspace(rfqId, signal) {
      const { data: workspace } = await call(invitation(rfqId), { signal })
      if (workspace?.rfqId !== id(rfqId) || !Array.isArray(workspace.items) || typeof workspace.canCreate !== 'boolean') invalid()
      return workspace
    },
    async supplierDetail(quotationId, rfqId, signal) {
      return versioned(await call(supplier(quotationId), { signal }), { quotationId, rfqId })
    },
    async create(rfqId, body, signal) {
      return versioned(await call(invitation(rfqId), { method: 'POST', body, signal }), { rfqId })
    },
    async replace(quotationId, rfqId, body, etag, signal) {
      return versioned(await call(supplier(quotationId), { method: 'PUT', body, ifMatch: condition(etag), signal }), { quotationId, rfqId })
    },
    async submit(quotationId, rfqId, etag, signal) {
      return versioned(await call(supplier(quotationId) + '/submit', { method: 'POST', ifMatch: condition(etag), signal }), { quotationId, rfqId })
    },
    async buyerList(rfqId, page, signal) {
      const { data } = await call('/rfqs/' + id(rfqId) + '/quotations?page=' + page, { signal })
      if (data?.rfqId !== id(rfqId) || !Array.isArray(data.data) || !data.page) invalid()
      return data
    },
    async buyerDetail(quotationId, signal) {
      const { data } = await call('/quotations/' + id(quotationId), { signal })
      if (data?.quotationId !== id(quotationId) || !Array.isArray(data.items) || !projectIdPattern.test(data.rfqId)) invalid()
      return data
    },
  }
}
