import { useCallback, useEffect, useState } from 'react'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { statusLabel, statuses } from '../material-requests/materialRequestValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Drawer, Empty, Failure, Instant, LinkButton, Loading, Pager, RequestStatus, ShortId } from './ManagerKit.jsx'
const pageSize = 12

/** Exact per-status totals from the list endpoint (one single-row page per status, read-only). */
function useStatusCounts(api, projectId, version = 0) {
  const [counts, setCounts] = useState(null)
  useEffect(() => {
    const controller = new AbortController()
    Promise.all(statuses.map(status => api.list(projectId, { status, page: 1, pageSize: 1 }, controller.signal).then(result => [status, result.page.totalItems])))
      .then(entries => { if (!controller.signal.aborted) setCounts(Object.fromEntries(entries)) }, () => { if (!controller.signal.aborted) setCounts(null) })
    return () => controller.abort()
  }, [api, projectId, version])
  return counts
}

/** ARCH-03 · Construction Demand Gallery. Manager monitoring only: no create, edit or submit controls. */
export function DemandGalleryPage({ api, tasks, projects, projectId }) {
  const [status, setStatus] = useState(''); const [page, setPage] = useState(1); const [open, setOpen] = useState(null)
  const projectRead = useProjectRead(useCallback(signal => projects.detail(projectId, signal), [projects, projectId]))
  const read = useProjectRead(useCallback(signal => api.list(projectId, { status, page, pageSize }, signal), [api, projectId, status, page]))
  const counts = useStatusCounts(api, projectId)
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Construction Demand Gallery') }])
  const total = counts ? Object.values(counts).reduce((sum, value) => sum + value, 0) : null
  const choose = value => { setStatus(value === 'ALL' ? '' : value); setPage(1) }

  return <div className="aw-page">
    <TopbarActions><span className="aw-role-chip">{t('Manager · Monitoring')}</span>
      <LinkButton href={`/projects/${projectId}/approvals`} variant="primary" icon="taskAlt">{t('Open Approval Center')}</LinkButton></TopbarActions>
    <section className="aw-banner" aria-labelledby="demand-title">
      <div className="aw-banner__text">
        <p className="aw-eyebrow"><span className="aw-eyebrow__bar" aria-hidden="true" /><span>{t('Field Material Demand')} · <ShortId value={projectId} /></span></p>
        <h1 id="demand-title" tabIndex={-1}>{t('Construction Demand Gallery')}</h1>
        <p className="aw-lede">{t('Manager monitoring view of field Material Requests. Creation, editing, and submission belong to Site Engineers; decisions happen in Approval Center.')}</p>
      </div>
      <div className="aw-banner__figure"><p className="aw-mono aw-figure">{total === null ? '—' : formatNumber(total)}</p><p className="aw-label">{t('Total Requests')}</p></div>
      <Chips className="aw-banner__chips" label={t('Filter by request status')} value={status || 'ALL'} onChange={choose} options={[
        { value: 'ALL', label: t('All'), count: total ?? undefined },
        ...statuses.map(code => ({ value: code, label: t(statusLabel(code)), count: counts?.[code] })),
      ]} />
    </section>
    {projectRead.status === 'error' && <Failure error={projectRead.error} onRetry={projectRead.reload} />}
    {read.status === 'loading' && <Loading label={t('Material Requests')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && (read.data.data.length
      ? <ul className="aw-gallery aw-gallery--3" aria-label={t('Material Requests')}>{read.data.data.map(row =>
        <li key={row.materialRequestId}><DemandCard api={api} tasks={tasks} summary={row} onOpen={() => setOpen(row.materialRequestId)} /></li>)}</ul>
      : <Empty title={status ? t('No Material Requests with status {status}', { status: t(statusLabel(status)) }) : t('No Material Requests found')}
        message={status ? t('Select another status filter to inspect field demand.') : t('Requests will appear when Site Engineers raise them.')} icon="inventory2" />)}
    {read.data && <Pager page={read.data.page} onPage={setPage} label={t('Material Requests pagination')} />}
    {open && <DemandDrawer api={api} tasks={tasks} requestId={open} projectId={projectId} onClose={() => setOpen(null)} />}
  </div>
}

function useLinkedTask(tasks, taskId) {
  return useProjectRead(useCallback(signal => taskId ? tasks.detail(taskId, signal).then(value => value.task) : Promise.resolve(null), [tasks, taskId]))
}

function DemandCard({ api, tasks, summary, onOpen }) {
  const detail = useProjectRead(useCallback(signal => api.detail(summary.materialRequestId, signal), [api, summary.materialRequestId]))
  const task = useLinkedTask(tasks, summary.taskId)
  const items = detail.data?.request.items ?? []
  return <article className="aw-card aw-demand">
    <div className="aw-demand__top"><ShortId value={summary.materialRequestId} /><RequestStatus status={summary.status} /></div>
    <div className="aw-person"><Avatar name={summary.requestedByName} />
      <div><p className="aw-strong"><bdi>{summary.requestedByName}</bdi></p>
        <p className="aw-muted aw-small">{summary.taskId ? (task.data ? <>{t('Task')}: <bdi>{task.data.title}</bdi></> : task.status === 'error' ? t('Linked Task unavailable') : t('Linked Task')) : t('No linked task')}</p></div></div>
    {detail.status === 'error' ? <p className="aw-muted aw-small">{t('Item details are unavailable. Open the request to retry.')}</p>
      : <ul className="aw-lines" aria-label={t('Requested materials')}>{(detail.data ? items.slice(0, 3) : []).map(item => <li key={item.materialRequestItemId}>
        <span><bdi>{item.materialName}</bdi></span><span className="aw-mono">{item.requestedQuantity} {item.unit}</span></li>)}
        {detail.status === 'loading' && <li className="aw-muted aw-small" aria-busy="true">{t('Loading items…')}</li>}
        {items.length > 3 && <li className="aw-muted aw-small">{t('+{count} more', { count: items.length - 3 })}</li>}</ul>}
    <div className="aw-card__foot">
      <span className="aw-mono aw-muted">{t('Required')} <Day value={summary.requiredDate} fallback="Not set" /></span>
      <button type="button" className="aw-text-btn" onClick={onOpen} aria-label={t('Inspect the request from {name}', { name: summary.requestedByName })}>
        <span>{t('Inspect ({count})', { count: summary.itemCount })}</span><Symbol name="arrowForward" size={16} /></button>
    </div>
  </article>
}

function DemandDrawer({ api, tasks, requestId, projectId, onClose }) {
  const read = useProjectRead(useCallback(signal => api.detail(requestId, signal), [api, requestId]))
  const request = read.data?.request
  const task = useLinkedTask(tasks, request?.taskId ?? null)
  return <Drawer tone="dark" onClose={onClose} kicker={<>{t('Material Request')} · <ShortId value={requestId} /></>}
    title={request ? t('Requested by {name}', { name: request.requestedByName }) : t('Material Request')}
    footer={<><span className="aw-muted aw-small">{t('Manager read-only monitoring')}</span>
      {request?.status === 'PENDING_APPROVAL'
        ? <LinkButton href={`/projects/${projectId}/approvals/${requestId}`} variant="primary" icon="taskAlt">{t('Review in Approval Center')}</LinkButton>
        : <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close')}</button>}</>}>
    {read.status === 'loading' && <Loading label={t('Material Request')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {request && <>
      <dl className="aw-facts">
        <div className="aw-kv"><dt>{t('Status')}</dt><dd><RequestStatus status={request.status} /></dd></div>
        <div className="aw-kv"><dt>{t('Created')}</dt><dd className="aw-mono"><Instant value={request.createdAt} /></dd></div>
        <div className="aw-kv"><dt>{t('Required')}</dt><dd className="aw-mono"><Day value={request.requiredDate} fallback="Not set" /></dd></div>
        <div className="aw-kv"><dt>{t('Linked Task')}</dt><dd>{request.taskId ? (task.data ? <bdi>{task.data.title}</bdi> : task.status === 'error' ? t('Linked Task unavailable') : <ShortId value={request.taskId} />) : t('No linked task')}</dd></div>
      </dl>
      <h3 className="aw-section-title">{t('Requested materials ({count})', { count: request.items.length })}</h3>
      {request.items.length ? <ul className="aw-list">{request.items.map(item => <li key={item.materialRequestItemId} className="aw-list-row aw-list-row--stack">
        <div className="aw-list-row__line"><span className="aw-strong"><bdi>{item.materialName}</bdi></span><span className="aw-mono">{item.requestedQuantity} {item.unit}</span></div>
        <p className="aw-muted aw-small">{item.specification ? <bdi>{item.specification}</bdi> : t('No specifications')}</p>
      </li>)}</ul> : <p className="aw-muted">{t('This request has no items yet.')}</p>}
      <LinkButton href={`/material-requests/${requestId}`} icon="visibility">{t('Open full request record')}</LinkButton>
    </>}
  </Drawer>
}
