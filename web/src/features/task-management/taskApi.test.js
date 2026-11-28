import assert from 'node:assert/strict'
import test from 'node:test'
import { createTaskApi } from './taskApi.js'

const projectId = '019a2f32-1234-7000-8000-000000000001'
const taskId = '019a2f32-1234-7000-8000-000000000023'
const tag = '"task-v1.' + 'A'.repeat(43) + '"'
const task = { projectId, taskId, title: 'Prepare site', status: 'NOT_STARTED', canManage: true, canOperate: true,
  assignedToUserId: null, assigneeName: null, dueDate: '2026-12-01' }

test('Task updates send an exact version through the authenticated client', async () => {
  const { signal } = new AbortController()
  const api = createTaskApi(async (path, options) => {
    assert.equal(path, '/tasks/' + taskId)
    assert.deepEqual(options, { method: 'PATCH', body: { dueDate: null }, ifMatch: tag, signal })
    return { data: { ...task, dueDate: null }, etag: tag }
  })
  assert.equal((await api.edit(taskId, { dueDate: null }, tag, signal)).task.dueDate, null)
})

test('Task responses from the wrong Project are rejected', async () => {
  const other = '019a2f32-1234-7000-8000-000000000022'
  const api = createTaskApi(async () => ({ data: { ...task, projectId: other }, etag: tag }))
  await assert.rejects(api.create(projectId, { title: 'Prepare site' }), { status: 503 })
})
