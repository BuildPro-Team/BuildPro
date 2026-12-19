// Remembers the Project the viewer last opened so project-scoped navigation (Team, Tasks, Material Requests,
// Approval Center, RFQs) keeps its context between screens. Only the Project identifier is stored, per tab;
// it grants nothing: every destination still loads through the server's Project access checks.
const key = 'buildpro.projectContext'
const pattern = /^\/projects\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})(?:\/|$)/i

function storage() {
  try { return typeof sessionStorage === 'undefined' ? null : sessionStorage } catch { return null }
}

export function projectFromPath(path) { return path.match(pattern)?.[1].toLowerCase() ?? null }

/** The Project in the current path, otherwise the last one remembered in this tab. */
export function projectContext(path, userId) {
  const current = projectFromPath(path)
  if (current) {
    try { storage()?.setItem(key, JSON.stringify({ userId, projectId: current })) } catch { /* Best effort only. */ }
    return current
  }
  try {
    const stored = JSON.parse(storage()?.getItem(key) ?? 'null')
    return stored?.userId === userId ? projectFromPath('/projects/' + stored.projectId) : null
  } catch { return null }
}

export function forgetProjectContext() {
  try { storage()?.removeItem(key) } catch { /* Best effort only. */ }
}
