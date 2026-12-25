import { useCallback } from 'react'
import { useProjectRead } from '../project-management/useProjectRequests.js'

export function useMaterialRequestProject(projects, projectId, initialProject = null) {
  const load = useCallback(signal => projects.detail(projectId, signal), [projects, projectId])
  const read = useProjectRead(load, initialProject ? { project: initialProject } : null)
  const status = read.data?.project.status

  // Use a fresh scoped read as a lifecycle check. The command still uses the request's revision.
  async function check(signal) {
    try {
      const latest = await load(signal)
      if (signal.aborted) return false
      read.replace(latest)
      return latest.project.status === 'ACTIVE'
    } catch (error) {
      if (!signal.aborted && error.name !== 'AbortError') read.fail(error)
      return false
    }
  }

  return { ...read, active: status === 'ACTIVE', completed: status === 'COMPLETED', check }
}
