import { useCallback, useMemo, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Day, Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Notice, Pill, RequestStatus } from '../manager-workspace/ManagerKit.jsx'
import { archiveCounts, isOwner, requestSections } from './siteModel.js'
import { IllustrativeTag, SiteVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const maxPages = 10
const categoryLabel = { PEER_RETURNED: 'Peer returned', PEER_DRAFT: 'Peer draft', PENDING_APPROVAL: 'Pending', APPROVED: 'Approved', REJECTED: 'Rejected' }
async function loadAll(load) {
  const rows = []; let page = 1; let result
  do { result = await load(page); rows.push(...result.data); page += 1 } while (page <= result.page.totalPages && page <= maxPages)
  return { rows, total: result.page.totalItems }
}

/** SE-04 · Material Requests Workspace, prioritised around what needs the engineer's attention first. */
export function SiteRequestsPage({ api, tasks, projects, projectId, user }) {
  const [filter, setFilter] = useState('ALL')
  const projectRead = useProjectRead(useCallback(signal => projects.detail(projectId, signal), [projects, projectId]))
  const read = useProjectRead(useCallback(signal => loadAll(page => api.list(projectId, { page, pageSize: 100 }, signal)), [api, projectId]))
  const taskRead = useProjectRead(useCallback(signal => loadAll(page => tasks.list(projectId, { page, pageSize: 100 }, signal)), [tasks, projectId]))
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Material Requests') }])
  const titles = useMemo(() => new Map((taskRead.data?.rows ?? []).map(task => [task.taskId, task.title])), [taskRead.data])
  const sections = useMemo(() => requestSections(read.data?.rows ?? [], user.id), [read.data, user.id])
  const counts = archiveCounts(sections.archive)
  const archive = filter === 'ALL' ? sections.archive : sections.archive.filter(row => row.category === filter)
  const active = project?.status === 'ACTIVE'
  const taskName = row => row.taskId ? (titles.get(row.taskId) ? <bdi>{titles.get(row.taskId)}</bdi> : t('Linked Task')) : t('No linked task')

  return <div className="aw-page">
    <TopbarActions>{active && <LinkButton href={`/projects/${projectId}/material-requests/new`} variant="primary" icon="add">{t('New Material Request')}</LinkButton>}</TopbarActions>
    <section className="aw-banner aw-banner--figure" aria-labelledby="se-requests-title">
      <div className="aw-banner__text"><Eyebrow>{t('Architectural Demand Studio')}</Eyebrow>
        <h1 id="se-requests-title" tabIndex={-1}>{t('Material Requests Workspace')}</h1>
        <p className="aw-lede">{t('Prioritised around what needs your attention first: returned requests, active drafts and submitted project demand.')}</p></div>
      <div className="aw-banner__figure"><p className="aw-mono aw-figure">{read.data ? formatNumber(read.data.rows.length) : '—'}</p><p className="aw-label">{t('Loaded requests')}</p></div>
    </section>
    {projectRead.status === 'error' && <Failure error={projectRead.error} onRetry={projectRead.reload} />}
    {!active && project && <Notice>{t('This Project is completed. New requests and edits are unavailable.')}</Notice>}
    {read.status === 'loading' && <Loading label={t('Material Requests')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && <>
      {read.data.total > read.data.rows.length && <Notice tone="warning">{t('Showing the first {loaded} of {total} requests.', { loaded: formatNumber(read.data.rows.length), total: formatNumber(read.data.total) })}</Notice>}
      <div className="aw-split aw-split--8-4">
        <section className="sw-section" aria-labelledby="attention-title">
          <header className="sw-section-head"><h2 id="attention-title">{t('Requires Your Attention')}</h2><Pill tone={sections.attention.length ? 'accent' : 'neutral'}>{t('{count} returned to you', { count: formatNumber(sections.attention.length) })}</Pill></header>
          {sections.attention.length ? <ul className="sw-stack">{sections.attention.map(row => <li key={row.materialRequestId} className="aw-card aw-card--pad sw-attention">
            <div className="sw-row-top"><RequestStatus status={row.status} /><span className="aw-mono aw-small aw-muted">{t('Required')} <Day value={row.requiredDate} fallback="Not set" /> · {t('Created')} <Instant value={row.createdAt} /></span></div>
            <p className="aw-strong">{t('{count} material lines', { count: formatNumber(row.itemCount) })} · {taskName(row)}</p>
            <p className="aw-small aw-muted">{t('Returned by a Manager for modification. Read the feedback, update the request and resubmit.')}</p>
            <div className="aw-actions">
              <LinkButton href={`/material-requests/${row.materialRequestId}`} icon="visibility">{t('View Manager Feedback')}</LinkButton>
              {active && <LinkButton href={`/material-requests/${row.materialRequestId}/edit`} variant="primary" icon="edit">{t('Continue Editing')}</LinkButton>}
            </div>
          </li>)}</ul> : <Empty title={t('Nothing is waiting for your changes.')} icon="taskAlt" />}
        </section>
        <section className="sw-section" aria-labelledby="prep-title">
          <header className="sw-section-head"><h2 id="prep-title">{t('In Preparation')}</h2><Pill tone="neutral">{t('{count} editable drafts', { count: formatNumber(sections.preparation.length) })}</Pill></header>
          {sections.preparation.length ? <ul className="sw-stack">{sections.preparation.map(row => <li key={row.materialRequestId} className="aw-card sw-draft">
            <div className="sw-draft__media"><SiteVisual visual={{ set: 'photo', name: 'roleProcurement' }} sizes="(max-width: 1100px) 100vw, 30vw" icon="inventory2" /><IllustrativeTag /></div>
            <div className="aw-card--pad sw-stack-tight">
              <p className="aw-label">{t('Draft')} · {project ? <bdi>{project.name}</bdi> : ''}</p>
              <p className="aw-strong">{t('{count} material lines', { count: formatNumber(row.itemCount) })}</p>
              <p className="aw-small">{t('Linked Task')}: {taskName(row)}</p>
              <p className="aw-small aw-muted">{t('Required')} <Day value={row.requiredDate} fallback="Not set" /> · {t('Created')} <Instant value={row.createdAt} /></p>
              {active && <LinkButton href={`/material-requests/${row.materialRequestId}/edit`} variant="primary" icon="edit">{t('Open in Request Builder')}</LinkButton>}
            </div>
          </li>)}</ul> : <Empty title={t('No drafts in preparation.')} message={active ? t('Start a new request from the catalog.') : undefined} icon="edit" />}
        </section>
      </div>
      <section className="aw-card aw-card--pad" aria-labelledby="archive-title">
        <header className="aw-card__header"><div><h2 id="archive-title">{t('Submitted & Decided Requests')}</h2>
          <p className="aw-small aw-muted">{t('Pending requests are frozen, approved and rejected records are immutable, and other engineers’ requests are read-only.')}</p></div></header>
        <Chips label={t('Filter submitted and decided requests')} value={filter} onChange={setFilter} options={[
          { value: 'ALL', label: t('All'), count: counts.ALL },
          ...['PENDING_APPROVAL', 'APPROVED', 'REJECTED', 'PEER_RETURNED', 'PEER_DRAFT'].filter(key => counts[key]).map(key => ({ value: key, label: t(categoryLabel[key]), count: counts[key] }))]} />
        {archive.length ? <div className="aw-table-wrap"><table className="aw-table">
          <caption className="sr-only">{t('Submitted and decided requests')}</caption>
          <thead><tr><th scope="col">{t('Status & scope')}</th><th scope="col">{t('Requester & linked task')}</th><th scope="col" className="aw-end">{t('Lines')}</th><th scope="col">{t('Dates')}</th><th scope="col" className="aw-end">{t('Details')}</th></tr></thead>
          <tbody>{archive.map(row => <tr key={row.materialRequestId}>
            <td><RequestStatus status={row.status} />{row.category.startsWith('PEER') && <span className="aw-small aw-muted aw-block">{t(categoryLabel[row.category])} · {t('Read-only')}</span>}</td>
            <td><span className="aw-strong aw-block"><bdi>{row.requestedByName}</bdi>{isOwner(row, user.id) ? ` · ${t('You')}` : ''}</span><span className="aw-small aw-muted">{taskName(row)}</span></td>
            <td className="aw-end aw-mono">{formatNumber(row.itemCount)}</td>
            <td className="aw-mono aw-small">{t('Required')} <Day value={row.requiredDate} fallback="Not set" /><br />{t('Created')} <Instant value={row.createdAt} /></td>
            <td className="aw-end"><a className="aw-text-btn" href={`/material-requests/${row.materialRequestId}`} onClick={followLink}
              aria-label={t('View the request from {name}', { name: row.requestedByName })}>{t('View Request')}<Symbol name="arrowForward" size={16} /></a></td>
          </tr>)}</tbody></table></div>
          : <Empty title={sections.archive.length ? t('No requests match this filter.') : t('No submitted or decided requests yet.')} icon="inventory2" />}
      </section>
    </>}
  </div>
}
