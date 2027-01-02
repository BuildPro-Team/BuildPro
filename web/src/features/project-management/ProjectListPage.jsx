import { useCallback, useEffect, useRef, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectCreateForm } from './ProjectCreateForm.jsx'
import { PageSizeSelect, ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectPagination } from './ProjectControls.jsx'
import { useProjectRead } from './useProjectRequests.js'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Symbol } from '../../components/Symbol.jsx'
import { ProjectCover } from '../../components/ArchitecturalImage.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'
import { TopbarActions } from '../../layouts/PageChrome.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'

// A one-shot "create" intent may arrive from another page's New Project action (history state only).
const createIntent = () => Boolean(history.state?.createProject)

// 03 · Projects Portfolio: gallery (featured editorial card + supporting cards) or compact list.
export function ProjectListPage({ api, manager, onCreated }) {
  const [query, setQuery] = useState({ search: '', status: '', page: 1, pageSize: 25, direction: 'asc' })
  const [view, setView] = useState('gallery')
  const [creating, setCreating] = useState(() => manager && createIntent()); const createButton = useRef(null)
  const load = useCallback(signal => api.list(query, signal), [api, query]); const onError = useCallback(error => { if ([403, 404].includes(error.status)) setCreating(false) }, [])
  const read = useProjectRead(load, null, onError)
  usePageTrail([{ workspace: true }, { label: t("Projects Portfolio") }])
  useEffect(() => { if (createIntent()) history.replaceState(null, '', location.pathname) }, [])
  function cancelCreate() { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }
  const ready = read.status === 'ready'
  const rows = ready ? read.data.data : []
  const page = ready ? read.data.page : null
  const first = page && page.totalItems ? (page.number - 1) * page.size + 1 : 0
  const last = page ? Math.min(page.totalItems, (page.number - 1) * page.size + rows.length) : 0
  return <section className="projects-page portfolio" aria-labelledby="projects-title">
    {manager && ![403, 404].includes(read.error?.status) && <TopbarActions>
      <button ref={createButton} type="button" className="bp-topbar-action" disabled={creating} onClick={() => setCreating(true)}><Symbol name="add" size={18} /><span>{t("New Project")}</span></button>
    </TopbarActions>}
    <header className="portfolio-header">
      <div className="portfolio-header__title">
        <p className="portfolio-eyebrow">{t("Authorized Portfolio")}{ready && <> · <span role="status">{t(page.totalItems === 1 ? '{count} Project available' : '{count} Projects available', { count: page.totalItems })}</span></>}</p>
        <h1 id="projects-title">{t("Projects Portfolio")}</h1>
        <p className="sr-only">{manager ? t('Manage your organization’s Projects and team access.') : t('Projects shared with you by your organization.')}</p>
      </div>
      <div className="portfolio-controls">
        <ProjectFilters label={t("Projects")} projectList toolbar query={query} onChange={setQuery} />
        <div className="portfolio-views" role="group" aria-label={t("View mode")}>
          <button type="button" aria-pressed={view === 'gallery'} onClick={() => setView('gallery')}><Symbol name="gridView" size={16} /><span>{t("Gallery")}</span></button>
          <button type="button" aria-pressed={view === 'list'} onClick={() => setView('list')}><Symbol name="viewList" size={16} /><span>{t("List")}</span></button>
        </div>
        <button type="button" className="portfolio-refresh" onClick={read.reload} aria-label={t("Refresh Projects")} title={t("Refresh Projects")}><Symbol name="refresh" size={18} /></button>
      </div>
    </header>
    {creating && manager && <ProjectCreateForm api={api} onCreated={onCreated} onCancel={cancelCreate} onDenied={error => { setCreating(false); read.fail(error) }} />}
    {read.status === 'loading' && <div className="portfolio-state"><ProjectLoading /></div>}
    {read.status === 'error' && <div className="portfolio-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
    {ready && <>
      {rows.length === 0 ? <div className="portfolio-empty"><EmptyState as="h2" variant={query.search || query.status ? 'search' : 'records'} title={t("No Projects found")} message={query.search || query.status ? t('Try another search or status filter.') : manager ? t('Create a Project to start managing your team’s access.') : t('Projects will appear when you are added as a member.')} /></div>
        : view === 'gallery' ? <Gallery projects={rows} manager={manager} /> : <ProjectTable projects={rows} />}
      <footer className="portfolio-footer">
        <span className="portfolio-mono">{page.totalItems ? t('Showing {from}–{to} of {total} projects', { from: formatNumber(first), to: formatNumber(last), total: formatNumber(page.totalItems) }) : t('Showing 0 projects')}</span>
        <div className="portfolio-footer__controls">
          <PageSizeSelect query={query} onChange={setQuery} />
          <ProjectPagination page={page} onPage={number => setQuery(previous => ({ ...previous, page: number }))} label={t("Projects")} />
        </div>
      </footer>
    </>}
  </section>
}

function StatusChip({ status }) {
  return <span className={`portfolio-status portfolio-status--${status.toLowerCase()}`}>{status === 'ACTIVE' && <span className="portfolio-status__dot" aria-hidden="true" />}{status === 'ACTIVE' ? t('Active') : t('Completed')}</span>
}

function Gallery({ projects, manager }) {
  const [featured, ...others] = projects
  const href = project => `/projects/${project.projectId}`
  return <div className="portfolio-gallery">
    <article className="portfolio-featured">
      <div className="portfolio-featured__media">
        <ProjectCover projectId={featured.projectId} className="portfolio-cover" sizes="(max-width: 1023px) 100vw, 760px" priority />
        <span className="portfolio-illustrative">{t("Illustrative Cover")}</span>
      </div>
      <div className="portfolio-featured__body">
        <div className="portfolio-featured__text">
          <StatusChip status={featured.status} />
          <h2><a href={href(featured)} onClick={followLink}>{featured.name}</a></h2>
          <p className="portfolio-mono portfolio-mono--md">{t("Created")} <ProjectDate value={featured.createdAt} /></p>
        </div>
        <div className="portfolio-featured__footer">
          <span className="portfolio-note">{manager ? t("Authorized Manager Workspace") : t("Shared with you")}</span>
          <a className="portfolio-button" href={href(featured)} onClick={followLink} aria-label={t('Open {name}', { name: featured.name })}><span>{t("Open Workspace")}</span><Symbol name="arrowForward" size={18} /></a>
        </div>
      </div>
    </article>
    {others.length > 0 && <ul className="portfolio-cards" aria-label={t("Projects")}>
      {others.map(project => <li key={project.projectId}><article className={`portfolio-card portfolio-card--${project.status.toLowerCase()}`}>
        <div className="portfolio-card__media">
          <ProjectCover projectId={project.projectId} className="portfolio-cover" sizes="(max-width: 767px) 100vw, (max-width: 1279px) 50vw, 420px" />
          <StatusChip status={project.status} />
        </div>
        <div className="portfolio-card__body">
          <div className="portfolio-card__text">
            <h3><a href={href(project)} onClick={followLink}>{project.name}</a></h3>
            <span className="portfolio-mono">{t("Created")} <ProjectDate value={project.createdAt} /></span>
          </div>
          <div className="portfolio-card__footer">
            <span className="portfolio-mono portfolio-illustrative-note">{t("Illustrative Cover")}</span>
            <a className="portfolio-link" href={href(project)} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}><span>{t("Open Workspace")}</span><Symbol name="arrowForward" size={16} /></a>
          </div>
        </div>
      </article></li>)}
    </ul>}
  </div>
}

function ProjectTable({ projects }) {
  return <div className="bp-table-wrap portfolio-table"><table className="bp-table bp-table--stack" aria-label={t("Projects")}>
    <thead><tr><th scope="col">{t("Project Name")}</th><th scope="col">{t("Status")}</th><th scope="col">{t("Created")}</th><th scope="col" className="bp-table__action">{t("Action")}</th></tr></thead>
    <tbody>{projects.map(project => <tr key={project.projectId} className={`bp-row--${project.status.toLowerCase()}`}>
      <th scope="row" data-label={t("Project Name")}><a className="bp-table__title" href={`/projects/${project.projectId}`} onClick={followLink}>{project.name}</a></th>
      <td data-label={t("Status")}><StatusChip status={project.status} /></td>
      <td data-label={t("Created")} className="portfolio-mono portfolio-mono--md"><ProjectDate value={project.createdAt} /></td>
      <td className="bp-table__action"><a className="portfolio-link" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>{t("Open Workspace")}</a></td>
    </tr>)}</tbody>
  </table></div>
}
