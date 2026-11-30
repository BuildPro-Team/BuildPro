import { projectIdPattern, strongEtag } from './projectValidation.js'

export class ProjectError extends Error {
  constructor(status = 0, code = 'NETWORK', fields = []) {
    super(projectMessage(status, code)); this.name = 'ProjectError'; this.status = status; this.code = code; this.fields = fields
  }
}
export function projectMessage(status, code) {
  if (code === 'AUTH_CSRF_INVALID') return 'The security check expired. Review your changes and submit again.'
  if (code === 'INVALID_RESPONSE') return 'The server response could not be verified. Reload the latest data before another action.'
  if (status === 401) return 'Your session has ended. Sign in again.'
  if (status === 403) return 'You no longer have permission to view or manage this Project.'
  if (status === 404) return 'This Project or member is unavailable or outside your access.'
  if (status === 412 || status === 428 || code === 'PROJECT_VERSION_CONFLICT') return 'This record changed. Reload the latest data, review your changes and try again deliberately.'
  if (code === 'PROJECT_HAS_UNFINISHED_TASKS') return 'Finish the remaining Tasks before completing this Project.'
  if (code === 'PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS') return 'Complete all outstanding purchase order deliveries before completing this project.'
  if (code === 'PROJECT_MEMBER_ASSIGNED_TASK') return 'Reassign this member’s unfinished Tasks before removing them.'
  if (code === 'PROJECT_MEMBER_EXISTS') return 'This person is already a Project member. Refresh the members list.'
  if (status === 409) return 'The Project state changed. Reload the latest details before another action.'
  if (status === 422) return 'Check the highlighted fields and try again.'
  if (status === 400) return 'The request could not be accepted. Check your input or reload the page.'
  if (status === 503) return 'Project access is temporarily unavailable. Your session has been kept. Try again when connected.'
  if (status === 413) return 'The request is too large. Use a shorter name.'
  return 'We couldn’t confirm the result. Reload the latest data before trying another action; a submitted change may have completed.'
}
const invalid = () => { throw new ProjectError(503, 'INVALID_RESPONSE') }
function uuid(value) { if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid(); return value.toLowerCase() }
function text(value) { if (typeof value !== 'string') invalid(); return value }
function date(value) { if (typeof value !== 'string' || !Number.isFinite(Date.parse(value))) invalid(); return value }
function roles(value) { if (!Array.isArray(value) || value.some(role => !['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].includes(role))) invalid(); return [...value] }
function project(value) {
  if (!value || !['ACTIVE', 'COMPLETED'].includes(value.status)) invalid()
  return { projectId: uuid(value.projectId), organizationId: uuid(value.organizationId), name: text(value.name), status: value.status, createdAt: date(value.createdAt) }
}
function member(value, projectId) {
  if (!value || uuid(value.projectId) !== uuid(projectId) || !strongEtag(value.etag, 'pm-v1')) invalid()
  return { projectId: uuid(value.projectId), userId: uuid(value.userId), joinedAt: date(value.joinedAt), fullName: text(value.fullName), buyerRoles: roles(value.buyerRoles), etag: value.etag }
}
function eligible(value) { if (!value) invalid(); return { userId: uuid(value.userId), fullName: text(value.fullName), buyerRoles: roles(value.buyerRoles) } }
function page(value, convert) {
  const meta = value?.page
  if (!Array.isArray(value?.data) || !meta || ![meta.number, meta.size, meta.totalItems, meta.totalPages].every(Number.isSafeInteger)
    || meta.number < 1 || meta.size < 1 || meta.size > 100 || meta.totalItems < 0 || meta.totalPages < 0 || value.data.length > meta.size) invalid()
  return { data: value.data.map(convert), page: { number: meta.number, size: meta.size, totalItems: meta.totalItems, totalPages: meta.totalPages } }
}
function query(values, members = false) {
  const params = new URLSearchParams({ page: String(values.page ?? 1), pageSize: String(values.pageSize ?? 25), sort: members ? 'fullName' : 'name', direction: values.direction ?? 'asc' })
  if (values.search) params.set('search', values.search)
  if (!members && values.status) params.set('status', values.status)
  return '?' + params.toString()
}
export function createProjectApi(authenticatedRequest) {
  const id = value => { if (typeof value !== 'string' || !projectIdPattern.test(value)) throw new ProjectError(400, 'PROJECT_INVALID_REQUEST'); return value.toLowerCase() }
  async function call(path, options) {
    try { return await authenticatedRequest(path, options) }
    catch (error) { if (error.name === 'AbortError') throw error; throw new ProjectError(error.status, error.code, error.fields ?? []) }
  }
  function versioned(response, expectedId) {
    if (!strongEtag(response.etag, 'p-v1')) invalid()
    const value = project(response.data)
    if (expectedId && value.projectId !== id(expectedId)) invalid()
    return { project: value, etag: response.etag }
  }
  return {
    async list(values = {}, signal) { return page((await call('/projects' + query(values), { signal })).data, project) },
    async detail(projectId, signal) { return versioned(await call('/projects/' + id(projectId), { signal }), projectId) },
    async create(name, signal) { return versioned(await call('/projects', { method: 'POST', body: { name }, signal })) },
    async rename(projectId, name, etag, signal) {
      if (!strongEtag(etag, 'p-v1')) throw new ProjectError(428, 'PROJECT_PRECONDITION_REQUIRED')
      return versioned(await call('/projects/' + id(projectId), { method: 'PATCH', body: { name }, ifMatch: etag, signal }), projectId)
    },
    async complete(projectId, etag, signal) {
      if (!strongEtag(etag, 'p-v1')) throw new ProjectError(428, 'PROJECT_PRECONDITION_REQUIRED')
      return versioned(await call('/projects/' + id(projectId) + '/complete', { method: 'POST', body: { expectedProjectRevision: etag.slice(1, -1) }, signal }), projectId)
    },
    async members(projectId, values = {}, signal) { return page((await call('/projects/' + id(projectId) + '/members' + query(values, true), { signal })).data, value => member(value, projectId)) },
    async eligible(projectId, values = {}, signal) { return page((await call('/projects/' + id(projectId) + '/eligible-members' + query(values, true), { signal })).data, eligible) },
    async add(projectId, userId, signal) {
      const response = await call('/projects/' + id(projectId) + '/members', { method: 'POST', body: { userId: id(userId) }, signal })
      const result = member(response.data, projectId)
      if (result.userId !== id(userId) || response.etag !== result.etag) invalid()
      return result
    },
    async remove(projectId, value, signal) {
      if (id(value.projectId) !== id(projectId) || !strongEtag(value.etag, 'pm-v1')) throw new ProjectError(428, 'PROJECT_PRECONDITION_REQUIRED')
      const response = await call('/projects/' + id(projectId) + '/members/' + id(value.userId), { method: 'DELETE', ifMatch: value.etag, signal })
      if (response.data !== null) invalid()
    },
  }
}
