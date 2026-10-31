// Isolated, synthetic browser-contract fixture. Live HTTPS evidence uses live-projects.mjs instead.
export const fixtureId = value => `019a2f32-1234-7000-8000-${value.toString(16).padStart(12, '0')}`
export const fixtureTag = (kind, version) => `"${kind}.${String(version).padStart(43, 'A')}"`
export async function projectsFixture(page, options = {}) {
  const userId = fixtureId(3); const orgId = fixtureId(2)
  let serial = 100; let revision = 1
  const state = {
    signedIn: options.signedIn ?? true, roles: options.roles ?? ['MANAGER'], next: null, meStatus: 200,
    calls: [], before: null, userId, projects: options.empty ? [] : [{ projectId: fixtureId(1), organizationId: orgId, name: 'Synthetic Harbor Project', status: 'ACTIVE', createdAt: '2026-10-28T00:00:00Z', etag: fixtureTag('p-v1', revision++) }],
    people: Array.from({ length: options.people ?? 3 }, (_, index) => ({ userId: fixtureId(10 + index), fullName: `Synthetic Person ${String(index + 1).padStart(2, '0')}`, buyerRoles: [index % 2 ? 'PROCUREMENT_OFFICER' : 'SITE_ENGINEER'] })),
    members: new Map(),
  }
  if (!state.roles.includes('MANAGER')) state.userId = fixtureId(50)
  for (const project of state.projects) state.members.set(project.projectId, [{ projectId: project.projectId, userId, fullName: 'Synthetic Manager', joinedAt: project.createdAt, buyerRoles: ['MANAGER'], etag: fixtureTag('pm-v1', revision++) }])
  const current = () => ({ user: { id: state.userId, fullName: state.userId === userId ? 'Synthetic Manager' : 'Synthetic New User', organizationId: orgId, roles: state.roles }, session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } })
  const projectDto = ({ etag: _etag, ...value }) => value
  function paged(values, url, field) {
    const search = (url.searchParams.get('search') ?? '').toLowerCase()
    let rows = values.filter(value => value[field].toLowerCase().includes(search))
    if (url.searchParams.get('status')) rows = rows.filter(value => value.status === url.searchParams.get('status'))
    rows.sort((a, b) => a[field].localeCompare(b[field]) || (a.projectId ?? a.userId).localeCompare(b.projectId ?? b.userId))
    if (url.searchParams.get('direction') === 'desc') rows.reverse()
    const number = Number(url.searchParams.get('page') ?? 1); const size = Number(url.searchParams.get('pageSize') ?? 25)
    return { data: rows.slice((number - 1) * size, number * size), page: { number, size, totalItems: rows.length, totalPages: Math.ceil(rows.length / size) } }
  }
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request(); const url = new URL(request.url()); const method = request.method()
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch(`http://127.0.0.1:5181${url.pathname}${url.search}`)
      return route.fulfill({ status: response.status, headers: { 'Content-Type': response.headers.get('Content-Type') || 'text/plain' }, body: Buffer.from(await response.arrayBuffer()) })
    }
    const body = request.postData() ? request.postDataJSON() : null
    state.calls.push({ path: url.pathname, query: url.searchParams.toString(), method, body, ifMatch: request.headers()['if-match'], csrf: request.headers()['x-csrf-token'], authorization: Boolean(request.headers().authorization) })
    const json = (value, status = 200, headers = {}) => route.fulfill({ status, contentType: 'application/json', headers: { 'Cache-Control': 'no-store', ...headers }, body: JSON.stringify(value) })
    const error = (status, code) => json({ status, code, requestId: 'synthetic-browser-request' }, status)
    if (url.pathname.endsWith('/auth/csrf')) return json({ requestToken: state.signedIn ? 'synthetic-bound-csrf' : 'synthetic-anonymous-csrf' })
    if (url.pathname.endsWith('/auth/login')) { state.signedIn = true; return json(current(), 200, { 'Set-Cookie': '__Host-buildpro-session=synthetic-only; Secure; HttpOnly; SameSite=Lax; Path=/' }) }
    if (url.pathname.endsWith('/auth/logout')) { state.signedIn = false; return route.fulfill({ status: 204, headers: { 'Set-Cookie': '__Host-buildpro-session=; Secure; HttpOnly; SameSite=Lax; Path=/; Max-Age=0' } }) }
    if (url.pathname.endsWith('/me')) return state.signedIn && state.meStatus === 200 ? json(current()) : error(state.meStatus === 503 ? 503 : 401, state.meStatus === 503 ? 'AUTH_UNAVAILABLE' : 'AUTH_REQUIRED')
    if (state.before) { const handled = await state.before({ route, url, method, body, json, error }); if (handled) return }
    if (!state.signedIn) return error(401, 'AUTH_REQUIRED')
    if (!state.roles.some(role => ['MANAGER', 'SITE_ENGINEER', 'PROCUREMENT_OFFICER'].includes(role))) return error(403, 'ACCESS_DENIED')
    const manager = state.roles.includes('MANAGER')
    if (method !== 'GET' && !manager) return error(403, 'ACCESS_DENIED')
    if (method !== 'GET' && request.headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
    if (state.next && state.next.method === method && (!state.next.path || state.next.path === url.pathname)) {
      const next = state.next; state.next = null
      if (next.change) next.change(state)
      return error(next.status, next.code)
    }
    const parts = url.pathname.split('/').filter(Boolean); const projectId = parts[3]
    if (parts.length === 3) {
      if (method === 'GET') return json(paged(state.projects.filter(project => manager || state.members.get(project.projectId)?.some(member => member.userId === state.userId)).map(projectDto), url, 'name'))
      const project = { projectId: fixtureId(serial++), organizationId: orgId, name: body.name.trim(), status: 'ACTIVE', createdAt: new Date().toISOString(), etag: fixtureTag('p-v1', revision++) }
      state.projects.push(project); state.members.set(project.projectId, [{ projectId: project.projectId, userId, fullName: 'Synthetic Manager', buyerRoles: ['MANAGER'], joinedAt: project.createdAt, etag: fixtureTag('pm-v1', revision++) }])
      return json(projectDto(project), 201, { ETag: project.etag })
    }
    const project = state.projects.find(value => value.projectId === projectId)
    if (!project || !manager && !state.members.get(projectId)?.some(member => member.userId === state.userId)) return error(404, 'RESOURCE_NOT_FOUND')
    if (parts.length === 4) {
      if (method === 'GET') return json(projectDto(project), 200, { ETag: project.etag })
      if (request.headers()['if-match'] !== project.etag) return error(412, 'PROJECT_VERSION_CONFLICT')
      if (project.status !== 'ACTIVE') return error(409, 'PROJECT_INVALID_TRANSITION')
      if (project.name !== body.name.trim()) { project.name = body.name.trim(); project.etag = fixtureTag('p-v1', revision++) }
      return json(projectDto(project), 200, { ETag: project.etag })
    }
    if (!manager) return error(403, 'ACCESS_DENIED')
    if (parts[4] === 'complete') {
      if (body.expectedProjectRevision !== project.etag.slice(1, -1)) return error(409, 'PROJECT_VERSION_CONFLICT')
      project.status = 'COMPLETED'; project.etag = fixtureTag('p-v1', revision++)
      return json(projectDto(project), 200, { ETag: project.etag })
    }
    const members = state.members.get(projectId)
    if (parts[4] === 'eligible-members') return json(paged(state.people.filter(person => !members.some(member => member.userId === person.userId)), url, 'fullName'))
    if (parts[4] === 'members') {
      if (method === 'GET') return json(paged(members, url, 'fullName'))
      if (method === 'POST') {
        if (members.some(member => member.userId === body.userId)) return error(409, 'PROJECT_MEMBER_EXISTS')
        const person = state.people.find(person => person.userId === body.userId); if (!person) return error(404, 'RESOURCE_NOT_FOUND')
        const member = { ...person, projectId, joinedAt: new Date().toISOString(), etag: fixtureTag('pm-v1', revision++) }; members.push(member)
        return json(member, 201, { ETag: member.etag })
      }
      const index = members.findIndex(member => member.userId === parts[5]); if (index < 0) return error(404, 'RESOURCE_NOT_FOUND')
      if (request.headers()['if-match'] !== members[index].etag) return error(412, 'PROJECT_VERSION_CONFLICT')
      members.splice(index, 1); return route.fulfill({ status: 204 })
    }
    return error(404, 'RESOURCE_NOT_FOUND')
  })
  return state
}
