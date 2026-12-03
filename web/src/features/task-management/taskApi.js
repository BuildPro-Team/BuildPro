import { projectIdPattern, strongEtag } from '../project-management/projectValidation.js'
import { datePattern, quantityError } from '../material-requests/materialRequestValidation.js'

export const taskStatuses = {
  NOT_STARTED: 'Not started',
  IN_PROGRESS: 'In progress',
  COMPLETED: 'Completed',
}
const taskErrors = {
  400: 'The request could not be accepted.',
  401: 'Your session has ended. Sign in again.',
  403: 'Your current access does not allow this action.',
  404: 'This Task or Project is unavailable to your account.',
  409: 'The Task or Project state changed. Review the latest details.',
  412: 'This record changed. Reload the latest data before retrying.',
  422: 'Check the Task fields and try again.',
  428: 'Reload the latest data before editing.',
  503: 'Tasks are temporarily unavailable. Try again.',
}
const stateErrors = {
  TASK_ASSIGNEE_REQUIRED: 'Assign an eligible Site Engineer before starting or completing this Task.',
  TASK_MATERIAL_REQUIREMENT_EXISTS: 'This Material already has a requirement. Edit its quantity instead.',
  TASK_PROJECT_COMPLETED: 'The completed Project is read-only.',
}
export class TaskError extends Error {
  constructor(status = 0, code, fields = []) {
    super(stateErrors[code] ?? taskErrors[status] ?? 'The Task request could not be completed. Reload before retrying.')
    this.status = status
    this.code = code
    this.fields = fields
  }
}

const invalid = () => { throw new TaskError(503, 'INVALID_RESPONSE') }
function id(value) { if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid(); return value.toLowerCase() }
function verifyTag(value, kind) { if (!strongEtag(value, kind)) invalid(); return value }
function task(value) {
  if (!value || typeof value.title !== 'string' || !Object.hasOwn(taskStatuses, value.status) ||
      typeof value.canManage !== 'boolean' || typeof value.canOperate !== 'boolean' ||
      value.dueDate != null && !datePattern.test(value.dueDate) ||
      value.assigneeName != null && typeof value.assigneeName !== 'string') invalid()
  return { ...value, taskId: id(value.taskId), projectId: id(value.projectId), assignedToUserId: value.assignedToUserId == null ? null : id(value.assignedToUserId) }
}
function requirement(value) {
  if (!value || typeof value.materialName !== 'string' || typeof value.unit !== 'string' || quantityError(value.requiredQuantity)) invalid()
  return { ...value, taskMaterialRequirementId: id(value.taskMaterialRequirementId),
    taskId: id(value.taskId), materialId: id(value.materialId), etag: verifyTag(value.etag, 'tmr-v1') }
}
function page(value, parse) {
  const meta = value?.page
  if (!Array.isArray(value?.data) || !meta || ![meta.number, meta.size, meta.totalItems, meta.totalPages].every(Number.isSafeInteger) ||
      meta.number < 1 || meta.size < 1 || meta.size > 100 || meta.totalItems < 0 || meta.totalPages < 0 || value.data.length > meta.size) invalid()
  return { data: value.data.map(parse), page: meta }
}

export function createTaskApi(request) {
  async function call(path, options) {
    try { return await request(path, options) }
    catch (error) { if (error.name === 'AbortError') throw error; throw new TaskError(error.status, error.code, error.fields) }
  }
  const taskPath = taskId => '/tasks/' + id(taskId)
  const reqsPath = taskId => taskPath(taskId) + '/material-requirements'
  function taskVersion(response, match) {
    const value = task(response.data)
    if (match.taskId && value.taskId !== id(match.taskId) || match.projectId && value.projectId !== id(match.projectId)) invalid()
    return { task: value, etag: verifyTag(response.etag, 'task-v1') }
  }
  function requirementVersion(response, match) {
    const value = requirement(response.data)
    if (value.etag !== response.etag || match.taskId && value.taskId !== id(match.taskId)
        || match.requirementId && value.taskMaterialRequirementId !== id(match.requirementId)) invalid()
    return value
  }
  return {
    async list(projectId, query, signal) {
      const params = new URLSearchParams({ page: query.page ?? 1, pageSize: query.pageSize ?? 25 })
      if (query.status) params.set('status', query.status)
      const response = await call(`/projects/${id(projectId)}/tasks?${params}`, { signal })
      if (typeof response.data?.canCreate !== 'boolean') invalid()
      const rows = page(response.data, task)
      if (rows.data.some(row => row.projectId !== id(projectId) || query.status && row.status !== query.status)) invalid()
      return { ...rows, canCreate: response.data.canCreate }
    },
    async detail(taskId, signal) { return taskVersion(await call(taskPath(taskId), { signal }), { taskId }) },
    async create(projectId, body, signal) {
      return taskVersion(await call(`/projects/${id(projectId)}/tasks`, { method: 'POST', body, signal }), { projectId })
    },
    async edit(taskId, body, ifMatch, signal) {
      return taskVersion(await call(taskPath(taskId), { method: 'PATCH', body, ifMatch: verifyTag(ifMatch, 'task-v1'), signal }), { taskId })
    },
    async advance(taskId, complete, ifMatch, signal) {
      return taskVersion(await call(taskPath(taskId) + (complete ? '/complete' : '/start'),
        { method: 'POST', ifMatch: verifyTag(ifMatch, 'task-v1'), signal }), { taskId })
    },
    async requirements(taskId, number, signal) {
      const rows = page((await call(reqsPath(taskId) + '?page=' + number, { signal })).data, requirement)
      if (rows.data.some(row => row.taskId !== id(taskId))) invalid()
      return rows
    },
    async addRequirement(taskId, body, signal) {
      return requirementVersion(await call(reqsPath(taskId), { method: 'POST', body, signal }), { taskId })
    },
    async editRequirement(requirementId, requiredQuantity, ifMatch, signal) {
      return requirementVersion(await call('/task-material-requirements/' + id(requirementId),
        { method: 'PATCH', body: { requiredQuantity }, ifMatch: verifyTag(ifMatch, 'tmr-v1'), signal }), { requirementId })
    },
  }
}
