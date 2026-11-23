import assert from 'node:assert/strict'
import test from 'node:test'
import { createAuthApi } from '../authentication/authApi.js'
import { createMaterialRequestApi, createMaterialRequestApprovalApi, MaterialRequestError } from './materialRequestApi.js'
import {
  canCreateMaterialRequests, canEditMaterialRequest, canReadMaterialRequests, normalizeSpecification,
  quantityError, requiredDateError, specificationError,
} from './materialRequestValidation.js'

// Synthetic adapter fixtures only; never load live credentials into test diagnostics.
const projectId = '019a2f32-1234-7000-8000-000000000001'
const requestId = '019a2f32-1234-7000-8000-000000000020'
const itemId = '019a2f32-1234-7000-8000-000000000030'
const materialId = '019a2f32-1234-7000-8000-000000000040'
const userId = '019a2f32-1234-7000-8000-000000000003'
const etag = '"mr-v1.' + 'A'.repeat(43) + '"'
const line = (overrides = {}) => ({ materialRequestItemId: itemId, materialId, materialName: 'Synthetic cement', requestedQuantity: '250.500', unit: 'bag', specification: null, ...overrides })
const request = (overrides = {}) => ({ materialRequestId: requestId, projectId, requestedByUserId: userId, requestedByName: 'Synthetic Engineer', status: 'DRAFT', requiredDate: '2026-12-01', createdAt: '2026-11-19T00:00:00Z', items: [line()], ...overrides })
const json = (value, headers = {}, status = 200) => new Response(JSON.stringify(value), { status, headers })

function harness(respond) {
  const calls = []
  const owner = createAuthApi({ origin: 'https://buildpro.test', fetchImpl: async (url, options) => {
    const parsed = new URL(url); calls.push({ path: parsed.pathname, query: parsed.searchParams, options, body: options.body && JSON.parse(options.body) })
    if (parsed.pathname.endsWith('/csrf')) return json({ requestToken: 'synthetic-binding' })
    return respond(parsed, options)
  } })
  return { api: createMaterialRequestApi(owner.authenticated), approvals: createMaterialRequestApprovalApi(owner.authenticated), calls }
}

test('adapters use the cookie/CSRF transport, exact bodies, mandatory If-Match and strong mr-v1 revisions', async () => {
  const { api, calls } = harness((url, options) => url.pathname.endsWith('/material-requests') && options.method === 'GET'
    ? json({ data: [{ ...request({ status: 'PENDING_APPROVAL' }), items: undefined, itemCount: 1 }], page: { number: 2, size: 10, totalItems: 11, totalPages: 2 } })
    : json(request(), { ETag: etag }, options.method === 'POST' && !url.pathname.endsWith('/submit') ? 201 : 200))
  const list = await api.list(projectId, { status: 'PENDING_APPROVAL', page: 2, pageSize: 10 })
  assert.equal(list.data[0].itemCount, 1)
  assert.equal((await api.detail(requestId)).request.items[0].requestedQuantity, '250.500')
  await api.create(projectId, '')
  await api.updateRequiredDate(requestId, '2027-01-02', etag)
  await api.addItem(requestId, { materialId, requestedQuantity: '1.5', specification: null }, etag)
  await api.changeItem(requestId, itemId, { specification: null }, etag)
  await api.removeItem(requestId, itemId, etag)
  await api.submit(requestId, etag)
  const business = calls.filter(call => !call.path.endsWith('/csrf'))
  assert.equal(business[0].query.toString(), 'page=2&pageSize=10&status=PENDING_APPROVAL')
  assert.deepEqual(business[2].body, { requiredDate: null })                                  // create never sends taskId/priority
  assert.deepEqual(business[3].body, { requiredDate: '2027-01-02' })
  assert.deepEqual(business[4].body, { materialId, requestedQuantity: '1.5', specification: null })
  assert.deepEqual(business[5].body, { specification: null })                                 // PATCH presence semantics
  assert.equal(business[5].path, `/api/v1/material-request-items/${itemId}`)
  for (const call of business.slice(6)) assert.equal(call.options.body, undefined)          // DELETE and submit carry no body
  for (const call of business.filter(call => call.options.method !== 'GET')) {
    assert.equal(call.options.headers['X-CSRF-TOKEN'], 'synthetic-binding')
    assert.equal(call.options.credentials, 'same-origin')
    assert.equal(call.options.headers.Authorization, undefined)
  }
  for (const call of business.slice(3)) assert.equal(call.options.headers['If-Match'], etag)
})

test('writes without a strong mr-v1 tag fail locally before any request', async () => {
  const { api, calls } = harness(() => json(request(), { ETag: etag }))
  for (const bad of [undefined, 'W/' + etag, '"p-v1.' + 'A'.repeat(43) + '"', etag.slice(1, -1)])
    await assert.rejects(api.submit(requestId, bad), error => error instanceof MaterialRequestError && error.status === 428)
  await assert.rejects(api.detail('../projects'), error => error.status === 400)
  assert.equal(calls.length, 0)
})

test('responses are verified fail-closed', async () => {
  for (const [body, headers] of [
    [request(), {}],                                                                         // missing ETag
    [request({ status: 'CLOSED' }), { ETag: etag }],
    [request({ requestedQuantity: 1, items: [line({ requestedQuantity: 1.5 })] }), { ETag: etag }],
    [request({ items: [line({ requestedQuantity: '1e3' })] }), { ETag: etag }],
    [request({ items: [line(), line({ materialRequestItemId: projectId })] }), { ETag: etag }], // duplicate Material
    [request({ materialRequestId: projectId }), { ETag: etag }],                             // different resource
    [request({ requiredDate: '01/12/2026' }), { ETag: etag }],
  ]) {
    const { api } = harness(() => json(body, headers))
    await assert.rejects(api.detail(requestId), error => error.code === 'INVALID_RESPONSE')
  }
  const { api } = harness(() => json({
    data: [{ ...request(), itemCount: 1 }],
    page: { number: 1, size: 25, totalItems: 1, totalPages: 1 },
  }))
  await assert.rejects(api.list(projectId, { status: 'PENDING_APPROVAL' }), error => error.code === 'INVALID_RESPONSE')
})

test('problem fields and codes map to safe messages without echoing server text', async () => {
  const { api } = harness(() => json({ status: 422, code: 'MATERIAL_REQUEST_VALIDATION_FAILED', detail: '<script>', errors: { requestedQuantity: ['x'] } }, {}, 422))
  await assert.rejects(api.addItem(requestId, { materialId, requestedQuantity: '1' }, etag), error => {
    assert.deepEqual(error.fields, ['requestedQuantity']); assert.doesNotMatch(error.message, /script/); return true
  })
  for (const [status, code, text] of [[409, 'MATERIAL_REQUEST_ITEM_EXISTS', /already in the request/], [422, 'MATERIAL_REQUEST_EMPTY', /at least one item/], [412, 'MATERIAL_REQUEST_VERSION_CONFLICT', /changed/]]) {
    const { api: failing } = harness(() => json({ status, code }, {}, status))
    await assert.rejects(failing.submit(requestId, etag), error => text.test(error.message))
  }
})

test('quantity grammar mirrors the server exactly', () => {
  for (const value of ['1', '0.001', '250.500', '999999999999999.999', '10.0']) assert.equal(quantityError(value), null, value)
  for (const value of ['', '0', '0.000', '01', '.5', '5.', '1.0001', '1e3', '-1', '+1', ' 1', '1,5', '1000000000000000', '١', 'NaN', null])
    assert.notEqual(quantityError(value), null, String(value))
})

test('specification and required date follow the shared text and calendar rules', () => {
  assert.equal(normalizeSpecification('  　 '), null)
  assert.equal(normalizeSpecification('  Grade 60 '), 'Grade 60')
  assert.equal(specificationError('😀'.repeat(2000)), null)
  assert.notEqual(specificationError('x'.repeat(2001)), null)
  assert.notEqual(specificationError('a\0b'), null)
  assert.notEqual(specificationError('\ud800'), null)
  for (const value of [null, '', '2026-12-01', '2024-02-29', '2020-01-01']) assert.equal(requiredDateError(value), null)
  for (const value of ['2026-02-29', '2026-13-01', '2026-1-01', '01/12/2026']) assert.notEqual(requiredDateError(value), null)
})

test('role predicates are UI hints only and require originator plus editable state', () => {
  const engineer = { id: userId.toUpperCase(), organizationId: projectId, roles: ['SITE_ENGINEER'] }
  assert.equal(canReadMaterialRequests({ organizationId: projectId, roles: ['SUPPLIER'] }), false)
  assert.equal(canReadMaterialRequests({ organizationId: null, roles: ['MANAGER'] }), false)
  assert.equal(canCreateMaterialRequests({ organizationId: projectId, roles: ['MANAGER'] }), false)
  assert.equal(canEditMaterialRequest({ ...engineer, roles: ['SITE_ENGINEER', 'MANAGER'] }, request()), false)
  assert.equal(canEditMaterialRequest(engineer, request()), true)
  assert.equal(canEditMaterialRequest(engineer, request({ status: 'MODIFICATION_REQUESTED' })), true)
  for (const status of ['PENDING_APPROVAL', 'APPROVED', 'REJECTED']) assert.equal(canEditMaterialRequest(engineer, request({ status })), false)
  assert.equal(canEditMaterialRequest({ ...engineer, id: projectId }, request()), false)
})

const changedTag = '"mr-v1.' + 'B'.repeat(42) + 'A"'
const decisions = [
  ['approve', 'APPROVED', null], ['reject', 'REJECTED', 'Wrong grade'],
  ['request-modification', 'MODIFICATION_REQUESTED', 'Check quantity'],
]

test('draft approval requests use the existing cookie/CSRF owner and send only comments plus If-Match', async () => {
  const { approvals, calls } = harness(url => {
    const [, status] = decisions.find(([action]) => url.pathname.endsWith('/' + action))
    return json(request({ status }), { ETag: changedTag })
  })
  for (const [action, status, reason] of decisions) {
    const result = await approvals.decide(requestId, action, reason, etag)
    assert.equal(result.request.status, status)
    assert.equal(result.etag, changedTag)
    const call = calls.at(-1)
    assert.equal(call.path, `/api/v1/material-requests/${requestId}/${action}`)
    assert.deepEqual(call.body, { comments: reason })
    assert.equal(call.options.method, 'POST')
    assert.equal(call.options.headers['If-Match'], etag)
    assert.equal(call.options.headers['X-CSRF-TOKEN'], 'synthetic-binding')
    assert.equal(call.options.credentials, 'same-origin')
    assert.equal(call.options.headers.Authorization, undefined)
  }
  const countBefore = calls.length
  await assert.rejects(approvals.decide(requestId, '../approve', null, etag), { status: 400 })
  await assert.rejects(approvals.decide(requestId, 'approve', null, '*'), { status: 428 })
  assert.equal(calls.length, countBefore)
})

test('a stale approval returns a sanitized conflict and waits for a deliberate retry after detail refresh', async () => {
  let first = true
  const { approvals, calls } = harness((url, options) => {
    if (options.method === 'GET') return json(request({ status: 'PENDING_APPROVAL' }), { ETag: changedTag })
    if (first) {
      first = false
      return json({ status: 412, code: 'MATERIAL_REQUEST_VERSION_CONFLICT', detail: 'private fixture detail' }, {}, 412)
    }
    return json(request({ status: 'REJECTED' }), { ETag: etag })
  })
  const draft = 'Hold until corrected'
  await assert.rejects(approvals.decide(requestId, 'reject', draft, etag), error => {
    assert.equal(error.status, 412)
    assert.doesNotMatch(error.message, /private fixture/)
    return true
  })
  assert.equal(calls.filter(x => x.path.endsWith('/reject')).length, 1)
  const fresh = await approvals.detail(requestId)
  assert.equal(calls.filter(x => x.path.endsWith('/reject')).length, 1)
  await approvals.decide(requestId, 'reject', draft, fresh.etag)
  assert.deepEqual(calls.at(-1).body, { comments: draft })
  assert.equal(calls.at(-1).options.headers['If-Match'], changedTag)
})

test('draft approval rejects success for a different request, outcome, or unchanged revision', async () => {
  for (const [value, tag] of [
    [request({ status: 'REJECTED' }), changedTag],
    [request({ status: 'APPROVED', materialRequestId: itemId }), changedTag],
    [request({ status: 'APPROVED' }), etag],
  ]) {
    const { approvals } = harness(() => json(value, { ETag: tag }))
    await assert.rejects(approvals.decide(requestId, 'approve', null, etag), { code: 'INVALID_RESPONSE' })
  }
})

test('draft history is a cancellable read and rejects a mismatched page, cross-resource rows and invalid audit fields', async () => {
  const row = { materialRequestDecisionId: itemId, materialRequestId: requestId, decidedByUserId: userId,
    decision: 'APPROVED', comments: null, decidedAt: '2026-11-23T10:05:00.123456Z' }
  const buildPage = (data, meta = {}) => ({ data, page: { number: 2, size: 1, totalItems: 2, totalPages: 2, ...meta } })
  const { approvals, calls } = harness(() => json(buildPage([row])))
  const signal = new AbortController().signal
  const result = await approvals.history(requestId, { page: 2, pageSize: 1 }, signal)
  assert.deepEqual(result.data, [row])
  assert.equal(calls.length, 1)
  assert.equal(calls[0].path, `/api/v1/material-requests/${requestId}/decisions`)
  assert.equal(calls[0].query.toString(), 'page=2&pageSize=1')
  assert.equal(calls[0].options.method, 'GET')
  assert.equal(calls[0].options.headers['If-Match'], undefined)
  assert.equal(calls[0].options.headers['X-CSRF-TOKEN'], undefined)
  for (const bad of [
    buildPage([row], { number: 1 }),
    buildPage([row], { totalPages: 5 }),
    buildPage([{ ...row, materialRequestId: projectId }]),
    buildPage([{ ...row, decision: 'PENDING_APPROVAL' }]),
    buildPage([{ ...row, comments: undefined }]),
    buildPage([{ ...row, decidedAt: '2026-11-23T10:05:00' }]),
    buildPage([{ ...row, decidedAt: '2026-02-30T10:05:00Z' }]),
    buildPage([{ ...row, decidedAt: '2026-11-23T24:00:00Z' }]),
    buildPage([{ ...row, comments: '\uD800' }]),
    buildPage([{ ...row, comments: 'Invalid\0comment' }]),
  ]) {
    const { approvals: malformed } = harness(() => json(bad))
    await assert.rejects(malformed.history(requestId, { page: 2, pageSize: 1 }), { code: 'INVALID_RESPONSE' })
  }
  await assert.rejects(approvals.history(requestId, { page: 2147483648, pageSize: 1 }, signal), { status: 400 })
  assert.equal(calls.length, 1)
  const pending = createMaterialRequestApprovalApi(async (_path, options) => {
    assert.equal(options.signal, signal)
    throw new DOMException('Cancelled', 'AbortError')
  })
  await assert.rejects(pending.history(requestId, {}, signal), { name: 'AbortError' })
})
