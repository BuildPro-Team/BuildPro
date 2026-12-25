import { useCallback, useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { readDashboard } from '../dashboard/dashboardApi.js'
import { createProjectApi } from '../project-management/projectApi.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Eyebrow, Failure, LinkButton, Loading, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { IllustrativeTag, SiteVisual } from './SiteVisual.jsx'
import './site-workspace.css'

/** SE-01 · Site Engineer Dashboard. Every figure comes from the server's authorized dashboard counts. */
export function SiteDashboard({ auth }) {
  const user = auth.current.user
  const dashboard = useProjectRead(useCallback(signal => readDashboard(auth.request, 'SITE_ENGINEER', signal), [auth.request]))
  const projectApi = useMemo(() => createProjectApi(auth.request), [auth.request])
  const projects = useProjectRead(useCallback(signal => projectApi.list({ pageSize: 25, status: 'ACTIVE' }, signal), [projectApi]))
  usePageTrail([{ workspace: true }, { label: t('Field Operations Command Center') }])
  const counts = Object.fromEntries((dashboard.data?.metrics ?? []).map(metric => [metric.key, metric.count]))
  const primary = projects.data?.data[0]
  const unfinished = (counts.tasksNotStarted ?? 0) + (counts.tasksInProgress ?? 0)
  const taskTotal = unfinished + (counts.tasksCompleted ?? 0)
  const share = value => taskTotal ? `${(value / taskTotal) * 100}%` : '0%'
  const area = path => primary ? `/projects/${primary.projectId}/${path}` : '/projects'

  return <div className="aw-page">
    <TopbarActions>
      <LinkButton href="/projects" icon="apartment">{t('Authorized Projects')}</LinkButton>
      <LinkButton href="/deliveries" variant="primary" icon="localShipping">{t('Site Receiving')}</LinkButton>
    </TopbarActions>
    <section className="sw-hero" aria-labelledby="se-dashboard-title">
      <div className="sw-hero__text">
        <Eyebrow>{t('Field Operations Readiness')}</Eyebrow>
        <h1 id="se-dashboard-title" tabIndex={-1}>{t('Welcome back, {name}', { name: user.fullName })}</h1>
        <p className="aw-lede">{t('Operational summary across your authorized construction projects, task execution, material demand and deliveries awaiting receipt.')}</p>
        {dashboard.status === 'ready' && <dl className="sw-stat-row">
          <div><dt>{t('Active projects')}</dt><dd className="aw-mono">{formatNumber(counts.activeProjects)}</dd></div>
          <div><dt>{t('Completed projects')}</dt><dd className="aw-mono">{formatNumber(counts.completedProjects)}</dd></div>
          <div><dt>{t('Shipment lines awaiting receipt')}</dt><dd className="aw-mono">{formatNumber(counts.pendingReceivingLines)}</dd></div>
          <div className={counts.overdueTasks ? 'sw-stat--alert' : undefined}><dt>{t('Overdue tasks')}</dt>
            <dd className="aw-mono">{formatNumber(counts.overdueTasks)}<span className="aw-small aw-muted"> {t('of {count} unfinished', { count: formatNumber(unfinished) })}</span></dd></div>
        </dl>}
      </div>
      <figure className="sw-hero__media">
        <SiteVisual visual={{ set: 'photo', name: 'authConstructionSite' }} priority sizes="(max-width: 1100px) 100vw, 40vw" icon="construction" />
        <figcaption className="sw-hero__caption">
          <IllustrativeTag />
          {primary ? <><span className="aw-label sw-on-dark">{t('Primary active context')}</span><strong><bdi>{primary.name}</bdi></strong>
            <LinkButton href={area('tasks')} variant="accent" icon="assignment">{t('Open Site Tasks')}</LinkButton></>
            : projects.status === 'ready' && <span className="sw-on-dark">{t('No active project is assigned to you yet.')}</span>}
        </figcaption>
      </figure>
    </section>
    {dashboard.status === 'loading' && <Loading label={t('dashboard')} />}
    {dashboard.status === 'error' && <Failure error={dashboard.error} onRetry={dashboard.reload} />}
    {dashboard.status === 'ready' && <div className="sw-dashboard-grid">
      <article className="aw-card aw-card--pad" aria-labelledby="se-tasks-title">
        <header className="aw-card__header"><div><h2 id="se-tasks-title">{t('Project Task Distribution')}</h2>
          <p className="aw-small aw-muted">{t('Tasks across your assigned projects ({count} total).', { count: formatNumber(taskTotal) })}</p></div>
          <LinkButton href={area('tasks')} icon="arrowForward">{t('Open Site Tasks')}</LinkButton></header>
        <div className="sw-distribution" role="img" aria-label={t('{notStarted} not started, {inProgress} in progress, {completed} completed', { notStarted: counts.tasksNotStarted, inProgress: counts.tasksInProgress, completed: counts.tasksCompleted })}>
          <span className="sw-distribution__neutral" style={{ inlineSize: share(counts.tasksNotStarted) }} />
          <span className="sw-distribution__accent" style={{ inlineSize: share(counts.tasksInProgress) }} />
          <span className="sw-distribution__success" style={{ inlineSize: share(counts.tasksCompleted) }} />
        </div>
        <dl className="sw-legend-grid">
          <div><dt><span className="sw-dot sw-dot--neutral" />{t('Not started')}</dt><dd className="aw-mono">{formatNumber(counts.tasksNotStarted)}</dd></div>
          <div><dt><span className="sw-dot sw-dot--accent" />{t('In progress')}</dt><dd className="aw-mono">{formatNumber(counts.tasksInProgress)}</dd></div>
          <div><dt><span className="sw-dot sw-dot--success" />{t('Completed')}</dt><dd className="aw-mono">{formatNumber(counts.tasksCompleted)}</dd></div>
        </dl>
        {counts.overdueTasks > 0 && <Notice tone="warning">{t('{count} unfinished tasks are past their due date (UTC).', { count: formatNumber(counts.overdueTasks) })}</Notice>}
      </article>
      <article className="aw-card aw-card--pad" aria-labelledby="se-requests-title">
        <header className="aw-card__header"><div><h2 id="se-requests-title">{t('Material Request Pipeline')}</h2>
          <p className="aw-small aw-muted">{t('Request counts across preparation and Manager review.')}</p></div>
          <LinkButton href={area('material-requests')} icon="inventory2">{t('Open Material Requests')}</LinkButton></header>
        <dl className="sw-pipeline">
          {[['draftRequests', 'Drafts', 'neutral'], ['pendingRequests', 'Pending', 'warning'], ['returnedRequests', 'Returned', 'accent'], ['approvedRequests', 'Approved', 'success'], ['rejectedRequests', 'Rejected', 'error']].map(([key, label, tone]) =>
            <div key={key} className={`sw-pipeline__step sw-pipeline__step--${tone}`}><dt>{t(label)}</dt><dd className="aw-mono">{formatNumber(counts[key])}</dd></div>)}
        </dl>
        {counts.returnedRequests > 0 && <Notice tone="warning" action={<LinkButton href={area('material-requests')} variant="secondary">{t('Review Feedback')}</LinkButton>}>
          <strong>{t('{count} returned for modification', { count: formatNumber(counts.returnedRequests) })}</strong> · {t('Review Manager feedback and update the request before resubmitting.')}</Notice>}
      </article>
      <section className="aw-card aw-card--pad sw-receiving-card" aria-labelledby="se-receiving-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Receiving queue (delivered only)')}</p><h2 id="se-receiving-title">{t('Deliveries Awaiting Receipt')}</h2></div>
          <Pill tone={counts.pendingReceivingLines ? 'warning' : 'success'}>{t('{count} lines pending', { count: formatNumber(counts.pendingReceivingLines) })}</Pill></header>
        {dashboard.data.preview.length ? <ul className="aw-list">{dashboard.data.preview.map(row => <li key={row.href}>
          <a className="sw-row-link" href={row.href} onClick={followLink}><Symbol name="localShipping" size={18} /><span className="aw-grow aw-mono"><bdi>{row.title}</bdi></span><Symbol name="arrowForward" size={16} /></a>
        </li>)}</ul> : <p className="aw-muted">{t('No delivered shipments are waiting for your receipt.')}</p>}
        <p className="aw-small aw-muted">{t('Shows up to 5 delivered shipments awaiting receipt, oldest arrival first.')}</p>
        <LinkButton href="/deliveries" icon="arrowForward">{t('View All Incoming Deliveries')}</LinkButton>
      </section>
    </div>}
  </div>
}
