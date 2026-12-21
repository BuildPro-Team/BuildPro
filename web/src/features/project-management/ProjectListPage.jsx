import { useCallback, useRef, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectCreateForm } from './ProjectCreateForm.jsx'
import { ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectPagination, ProjectStatus } from './ProjectControls.jsx'
import { useProjectRead } from './useProjectRequests.js'
import { t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'

export function ProjectListPage({ api, manager, onCreated }) {
  const [query, setQuery] = useState({ search: '', status: '', page: 1, pageSize: 25, direction: 'asc' })
  const [creating, setCreating] = useState(false); const createButton = useRef(null)
  const load = useCallback(signal => api.list(query, signal), [api, query]); const onError = useCallback(error => { if ([403, 404].includes(error.status)) setCreating(false) }, [])
  const read = useProjectRead(load, null, onError)
  function cancelCreate() { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }
  return <section className="projects-page" aria-labelledby="projects-title">
    <header className="project-page-header"><div><span className="eyebrow">{t("Workspace")}</span><h1 id="projects-title">{t("Projects")}</h1><p>{manager ? t('Manage your organization’s Projects and team access.') : t('Projects shared with you by your organization.')}</p></div>
      {manager && ![403, 404].includes(read.error?.status) && <button ref={createButton} className="auth-primary" disabled={creating} onClick={() => setCreating(true)}>{t("New Project")}</button>}
    </header>
    {creating && manager && <ProjectCreateForm api={api} onCreated={onCreated} onCancel={cancelCreate} onDenied={error => { setCreating(false); read.fail(error) }} />}
    <div className="project-panel"><ProjectFilters label={t("Projects")} projectList query={query} onChange={setQuery} /><button className="project-refresh" onClick={read.reload}>{t("Refresh Projects")}</button>
      {read.status === 'loading' && <ProjectLoading />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && <>
        <p className="project-result-count" role="status">{t(read.data.page.totalItems === 1 ? '{count} Project available' : '{count} Projects available', { count: read.data.page.totalItems })}</p>
        {read.data.data.length ? <div className="bp-table-wrap"><table className="bp-table bp-table--stack" aria-label={t("Projects")}>
          <thead><tr><th scope="col">{t("Project")}</th><th scope="col">{t("Status")}</th><th scope="col">{t("Created")}</th><th scope="col" className="bp-table__action">{t("Action")}</th></tr></thead>
          <tbody>{read.data.data.map(project => <tr key={project.projectId} className={`bp-row--${project.status.toLowerCase()}`}>
            <th scope="row" data-label={t("Project")}><span className="bp-table__lead"><span className="bp-thumb" aria-hidden="true"><Icon name="building" size={18} /></span><a className="bp-table__title" href={`/projects/${project.projectId}`} onClick={followLink}>{project.name}</a></span></th>
            <td data-label={t("Status")}><ProjectStatus status={project.status} /></td>
            <td data-label={t("Created")}><ProjectDate value={project.createdAt} /></td>
            <td className="bp-table__action"><a className="bp-row-action" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>{t("Open Project")}{' '}<span className="directional-arrow" aria-hidden="true">›</span></a></td>
          </tr>)}</tbody>
        </table></div> : <EmptyState as="h2" variant={query.search || query.status ? 'search' : 'records'} title={t("No Projects found")} message={query.search || query.status ? t('Try another search or status filter.') : manager ? t('Create a Project to start managing your team’s access.') : t('Projects will appear when you are added as a member.')} />}
        <ProjectPagination page={read.data.page} onPage={page => setQuery(previous => ({ ...previous, page }))} label={t("Projects")} />
      </>}
    </div>
  </section>
}
