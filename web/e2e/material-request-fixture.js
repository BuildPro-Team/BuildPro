// Isolated, synthetic browser-contract fixture for Material Requests (Issue #34). It layers on the
// Project fixture through its `before` hook; no live services or credentials are involved.
import { fixtureId, fixtureTag, projectsFixture } from './project-fixture.js'

export const materialProjectId = fixtureId(1)
export async function materialRequestsFixture(page, options = {}) {
  const roles = options.roles ?? ['SITE_ENGINEER']
  const state = await projectsFixture(page, { roles })
  let serial = 700; let revision = 900
  const mr = state.mr = {
    requests: [], next: null,
    materials: [
      { materialId: fixtureId(601), materialCategoryId: fixtureId(600), materialCategoryName: 'Structural', name: 'Synthetic cement', defaultUnit: 'bag', specification: null },
      { materialId: fixtureId(602), materialCategoryId: fixtureId(600), materialCategoryName: 'Structural', name: 'Synthetic rebar', defaultUnit: 'ton', specification: 'Grade 60' },
    ],
  }
  const projectId = materialProjectId
  if (!roles.includes('MANAGER')) state.members.get(projectId).push({ projectId, userId: state.userId, fullName: 'Synthetic Engineer', buyerRoles: roles, joinedAt: '2026-10-28T00:00:00Z', etag: fixtureTag('pm-v1', 800) })
  const owner = options.ownerId ?? state.userId
  for (const status of options.seed ?? []) mr.requests.push({ materialRequestId: fixtureId(serial++), projectId, requestedByUserId: owner, requestedByName: 'Synthetic Engineer', status, requiredDate: null, createdAt: '2026-11-19T08:00:00Z', items: [{ materialRequestItemId: fixtureId(serial++), materialId: mr.materials[0].materialId, materialName: 'Synthetic cement', requestedQuantity: '5', unit: 'bag', specification: null }], etag: fixtureTag('mr-v1', revision++) })
  const dto = ({ etag: _etag, ...value }) => value
  const reader = () => roles.some(role => ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].includes(role))
  // The Project fixture skips its own routing only when `before` resolves truthy.
  state.before = async context => (await handle(context)) !== false
  async function handle({ route, url, method, body, json, error }) {
    const parts = url.pathname.split('/').filter(Boolean) // api, v1, ...
    const request = route.request()
    if (parts[2] === 'materials' && parts.length === 3) {
      if (!roles.some(role => ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER', 'SUPPLIER'].includes(role))) return error(403, 'ACCESS_DENIED')
      const search = (url.searchParams.get('search') ?? '').toLowerCase(); const rows = mr.materials.filter(value => value.name.toLowerCase().includes(search))
      return json({ data: rows, page: { number: 1, size: 25, totalItems: rows.length, totalPages: rows.length ? 1 : 0 } })
    }
    const listPath = parts[2] === 'projects' && parts[4] === 'material-requests'
    if (!listPath && parts[2] !== 'material-requests' && parts[2] !== 'material-request-items') return false
    if (!state.signedIn) return error(401, 'AUTH_REQUIRED')
    if (!reader()) return error(403, 'ACCESS_DENIED')
    if (method !== 'GET') {
      if (!roles.includes('SITE_ENGINEER')) return error(403, 'ACCESS_DENIED')
      if (request.headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
    }
    if (mr.next && mr.next.method === method) { const next = mr.next; mr.next = null; next.change?.(mr); return error(next.status, next.code) }
    const touch = value => { value.etag = fixtureTag('mr-v1', revision++); return json(dto(value), 200, { ETag: value.etag }) }
    if (listPath) {
      if (parts[3] !== projectId) return error(404, 'RESOURCE_NOT_FOUND')
      if (method === 'GET') {
        let rows = mr.requests.filter(value => value.projectId === projectId)
        if (url.searchParams.get('status')) rows = rows.filter(value => value.status === url.searchParams.get('status'))
        return json({ data: rows.map(({ items, etag: _etag, ...value }) => ({ ...value, itemCount: items.length })), page: { number: 1, size: 25, totalItems: rows.length, totalPages: rows.length ? 1 : 0 } })
      }
      const created = { materialRequestId: fixtureId(serial++), projectId, requestedByUserId: state.userId, requestedByName: 'Synthetic Engineer', status: 'DRAFT', requiredDate: body.requiredDate, createdAt: new Date().toISOString(), items: [], etag: fixtureTag('mr-v1', revision++) }
      mr.requests.unshift(created)
      return json(dto(created), 201, { ETag: created.etag })
    }
    const value = parts[2] === 'material-requests'
      ? mr.requests.find(item => item.materialRequestId === parts[3])
      : mr.requests.find(item => item.items.some(line => line.materialRequestItemId === parts[3]))
    if (!value) return error(404, 'RESOURCE_NOT_FOUND')
    if (method === 'GET' && parts[4] === 'decisions') {
      if (!roles.includes('MANAGER') && !(roles.includes('SITE_ENGINEER') && value.requestedByUserId === state.userId)) return error(404, 'RESOURCE_NOT_FOUND')
      return json({ data: [], page: { number: 1, size: 25, totalItems: 0, totalPages: 0 } })
    }
    if (method === 'GET') return json(dto(value), 200, { ETag: value.etag })
    if (value.requestedByUserId !== state.userId) return error(403, 'ACCESS_DENIED')
    const ifMatch = request.headers()['if-match']
    if (!ifMatch) return error(428, 'MATERIAL_REQUEST_PRECONDITION_REQUIRED')
    if (ifMatch !== value.etag) return error(412, 'MATERIAL_REQUEST_VERSION_CONFLICT')
    if (!['DRAFT', 'MODIFICATION_REQUESTED'].includes(value.status)) return error(409, 'MATERIAL_REQUEST_INVALID_TRANSITION')
    if (parts[2] === 'material-request-items') {
      const index = value.items.findIndex(line => line.materialRequestItemId === parts[3])
      if (method === 'DELETE') value.items.splice(index, 1)
      else Object.assign(value.items[index], body)
      return touch(value)
    }
    if (parts[4] === 'submit') {
      if (!value.items.length) return error(422, 'MATERIAL_REQUEST_EMPTY')
      value.status = 'PENDING_APPROVAL'; return touch(value)
    }
    if (parts[4] === 'items') {
      if (value.items.some(line => line.materialId === body.materialId)) return error(409, 'MATERIAL_REQUEST_ITEM_EXISTS')
      const material = mr.materials.find(item => item.materialId === body.materialId)
      if (!material) return json({ status: 422, code: 'MATERIAL_REQUEST_VALIDATION_FAILED', errors: { materialId: ['Unavailable.'] } }, 422)
      value.items.push({ materialRequestItemId: fixtureId(serial++), materialId: material.materialId, materialName: material.name, requestedQuantity: body.requestedQuantity, unit: material.defaultUnit, specification: body.specification })
      value.etag = fixtureTag('mr-v1', revision++)
      return json(dto(value), 201, { ETag: value.etag })
    }
    value.requiredDate = body.requiredDate; return touch(value)
  }
  return state
}
