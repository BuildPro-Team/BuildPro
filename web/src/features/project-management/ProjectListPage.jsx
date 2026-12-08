import { useCallback, useRef, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectCreateForm } from './ProjectCreateForm.jsx'
import { ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectPagination, ProjectStatus } from './ProjectControls.jsx'
import { useProjectRead } from './useProjectRequests.js'

export function ProjectListPage({ api, manager, onCreated }) {
  const [query, setQuery] = useState({ search: '', status: '', page: 1, pageSize: 25, direction: 'asc' })
  const [creating, setCreating] = useState(false); const createButton = useRef(null)
  const load = useCallback(signal => api.list(query, signal), [api, query]); const onError = useCallback(error => { if ([403, 404].includes(error.status)) setCreating(false) }, [])
  const read = useProjectRead(load, null, onError)
  function cancelCreate() { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }
  return <section className="projects-page" aria-labelledby="projects-title">
    <header className="project-page-header"><div><span className="eyebrow">Workspace</span><h1 id="projects-title">Projects</h1><p>{manager ? 'Manage your organization’s Projects and team access.' : 'Projects shared with you by your organization.'}</p></div>
      {manager && ![403, 404].includes(read.error?.status) && <button ref={createButton} className="auth-primary" disabled={creating} onClick={() => setCreating(true)}>New Project</button>}
    </header>
    {creating && manager && <ProjectCreateForm api={api} onCreated={onCreated} onCancel={cancelCreate} onDenied={error => { setCreating(false); read.fail(error) }} />}
    <div className="project-panel"><ProjectFilters label="Projects" projectList query={query} onChange={setQuery} /><button className="project-refresh" onClick={read.reload}>Refresh Projects</button>
      {read.status === 'loading' && <ProjectLoading />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && <>
        <p className="project-result-count" role="status">{read.data.page.totalItems} {read.data.page.totalItems === 1 ? 'Project' : 'Projects'} available</p>
        {read.data.data.length ? <div className="bp-table-wrap"><table className="bp-table bp-table--stack" aria-label="Projects">
          <thead><tr><th scope="col">Project</th><th scope="col">Status</th><th scope="col">Created</th><th scope="col" className="bp-table__action">Action</th></tr></thead>
          <tbody>{read.data.data.map(project => <tr key={project.projectId}>
            <th scope="row" data-label="Project"><a className="bp-table__title" href={`/projects/${project.projectId}`} onClick={followLink}>{project.name}</a></th>
            <td data-label="Status"><ProjectStatus status={project.status} /></td>
            <td data-label="Created"><ProjectDate value={project.createdAt} /></td>
            <td className="bp-table__action"><a className="bp-row-action" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={`Open ${project.name}`}>Open Project <span aria-hidden="true">›</span></a></td>
          </tr>)}</tbody>
        </table></div> : <div className="project-state"><h2>No Projects found</h2><p>{query.search || query.status ? 'Try another search or status filter.' : manager ? 'Create a Project to start managing your team’s access.' : 'Projects will appear when you are added as a member.'}</p></div>}
        <ProjectPagination page={read.data.page} onPage={page => setQuery(previous => ({ ...previous, page }))} label="Projects" />
      </>}
    </div>
  </section>
}
