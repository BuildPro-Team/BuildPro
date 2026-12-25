import { useCallback, useEffect, useMemo, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice } from '../project-management/ProjectControls.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { createProjectApi } from '../project-management/projectApi.js'
import { canManageProjects } from '../project-management/projectValidation.js'
import { createRfqApi } from '../rfq-management/rfqApi.js'
import { Symbol } from '../../components/Symbol.jsx'
import { ProjectCover } from '../../components/ArchitecturalImage.jsx'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { dashboardRoles, dashboardViews, readDashboard } from './dashboardApi.js'
import { countsOf, firstName, getManagerLayout, greetingKey, hasTaskCounts, managerLayouts, setManagerLayout } from './dashboardPresentation.js'
import { Card, CountPill, DecisionRows, HeroMetric, MetricTile, PreviewRows, ProjectCard, TaskBar } from './DashboardSections.jsx'
import './dashboard.css'
import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'

const workspaceNames = { MANAGER: 'Manager Workspace', PROCUREMENT_OFFICER: 'Procurement Officer Workspace', SITE_ENGINEER: 'Site Engineer Workspace', SUPPLIER: 'Supplier Workspace' }
const layoutNames = { executive: 'Executive Dashboard', command: 'Command Center', site: 'Site-First Workspace' }

export function DashboardPage({ auth }) {
  const roles = dashboardRoles(auth.current.user)
  const [selectedRole, selectRole] = useState(roles[0])
  const role = roles.includes(selectedRole) ? selectedRole : roles[0]
  if (!role) return <section className="projects-page">
    <h1>{t("Dashboard")}</h1>
    <ProjectNotice>{t("This dashboard is unavailable to your account.")}</ProjectNotice>
  </section>
  return <DashboardView auth={auth} roles={roles} role={role} onSelectRole={selectRole} />
}

function DashboardView({ auth, roles, role, onSelectRole }) {
  const { request, retry } = auth
  const user = auth.current.user
  const view = dashboardViews[role]
  const [layout, chooseLayout] = useState(getManagerLayout)
  const presentation = role === 'MANAGER' ? layout : role === 'PROCUREMENT_OFFICER' ? 'matrix' : 'overview'
  const load = useCallback(signal => readDashboard(request, role, signal), [request, role])
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const read = useProjectRead(load, null, onError)
  const name = firstName(user.fullName)
  usePageTrail([{ label: t(workspaceNames[role]) }, {
    label: presentation === 'matrix' ? t('Procurement Matrix') : presentation === 'overview' ? t('{role} dashboard', { role: t(view.label) }) : t(layoutNames[presentation]),
  }])

  function pickLayout(value) { setManagerLayout(value); chooseLayout(value) }

  const toolbar = <div className="dashboard-toolbar">
    {roles.length > 1 && <label className="dashboard-select"><span>{t("Dashboard view")}</span>
      <select value={role} onChange={event => onSelectRole(event.target.value)}>
        {roles.map(value => <option key={value} value={value}>{t(dashboardViews[value].label)}</option>)}
      </select>
    </label>}
    {role === 'MANAGER' && <div className="dashboard-layouts" role="group" aria-label={t("Dashboard layout")}>
      {managerLayouts.map(value => <button key={value} type="button" aria-pressed={layout === value} onClick={() => pickLayout(value)}>{t(layoutNames[value])}</button>)}
    </div>}
    <button type="button" className="dashboard-refresh" onClick={read.reload} disabled={read.status === 'loading'}><Symbol name="refresh" size={18} /><span>{t("Refresh dashboard")}</span></button>
  </div>

  const state = <>
    {read.status === 'loading' && <div className="dashboard-card dashboard-state"><ProjectLoading label={t("dashboard")} /></div>}
    {read.error && <div className="dashboard-card dashboard-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
    {read.data?.metrics.every(metric => metric.count === 0) && <ProjectNotice>{t("No activity in this view yet.")}</ProjectNotice>}
  </>

  const props = { auth, view, read, name, toolbar, state, role }
  return <section className={`dashboard-page dashboard-page--${presentation}`}>
    {canManageProjects(user) && role === 'MANAGER' && <TopbarActions>
      <button type="button" className="bp-topbar-action" onClick={() => navigate('/projects', { state: { createProject: true } })}><Symbol name="add" size={18} /><span>{t("New Project")}</span></button>
    </TopbarActions>}
    {presentation === 'executive' ? <ExecutiveDashboard {...props} />
      : presentation === 'command' ? <CommandCenter {...props} />
        : presentation === 'site' ? <SiteFirst {...props} />
          : presentation === 'matrix' ? <ProcurementMatrix {...props} />
            : <RoleOverview {...props} />}
  </section>
}

// Active Projects for the Manager presentations, read through the existing Projects list API.
function useActiveProjects(request) {
  const api = useMemo(() => createProjectApi(request), [request])
  const load = useCallback(signal => api.list({ status: 'ACTIVE', page: 1, pageSize: 4, direction: 'asc' }, signal), [api])
  return useProjectRead(load)
}

const metricMap = read => new Map((read.data?.metrics ?? []).map(metric => [metric.key, metric]))
const Greeting = ({ name }) => <h1 className="dashboard-hero__title" id="dashboard-greeting">{t(greetingKey(), { name })}</h1>

function HeroPattern({ variant = 'executive' }) {
  return variant === 'project'
    ? <svg className="dashboard-hero__pattern dashboard-hero__pattern--narrow" viewBox="0 0 400 260" fill="none" aria-hidden="true" focusable="false"><path d="M60 260V60L200 20L340 60V260" stroke="#E6AE55" strokeWidth="1.2" /><line x1="200" y1="20" x2="200" y2="260" stroke="#DBF7F0" strokeWidth="0.8" /></svg>
    : variant === 'command'
      ? <svg className="dashboard-hero__pattern dashboard-hero__pattern--orb" viewBox="0 0 300 300" fill="none" aria-hidden="true" focusable="false"><circle cx="220" cy="220" r="140" stroke="#E6AE55" strokeWidth="1" /><path d="M80 300L220 80L300 200" stroke="#DBF7F0" strokeWidth="1.2" /><rect x="160" y="140" width="90" height="140" stroke="#E6AE55" strokeWidth="0.9" /></svg>
      : <svg className="dashboard-hero__pattern" viewBox="0 0 600 320" fill="none" aria-hidden="true" focusable="false"><path d="M120 320L320 40L520 320" stroke="#E6AE55" strokeWidth="1.2" /><path d="M220 320L400 80L580 320" stroke="#DBF7F0" strokeWidth="1" /><line x1="0" y1="180" x2="600" y2="180" stroke="#DBF7F0" strokeWidth="0.75" strokeDasharray="4 6" /><rect x="380" y="60" width="160" height="200" stroke="#E6AE55" strokeWidth="0.8" /></svg>
}

function ManagerSentence({ metrics }) {
  const active = metrics.get('activeProjects')?.count ?? 0
  const pending = metrics.get('pendingApprovals')?.count ?? 0
  return <>{t(active === 1 ? '{count} active project is underway' : '{count} active projects are underway', { count: formatNumber(active) })}{' '}
    {t(pending === 1 ? 'with {count} Material Request awaiting your approval decision.' : 'with {count} Material Requests awaiting your approval decision.', { count: formatNumber(pending) })}</>
}

function ActiveProjectList({ projects, completed }) {
  return <Card id="dashboard-projects" title={t("Active Projects")} aside={completed !== undefined && projects.data
    ? <span className="dashboard-mono">{t('{active} Active · {completed} Completed', { active: formatNumber(projects.data.page.totalItems), completed: formatNumber(completed) })}</span> : null}>
    {projects.status === 'loading' && <p className="dashboard-empty" aria-busy="true">{t("Loading Projects…")}</p>}
    {projects.status === 'error' && <p className="dashboard-empty">{t("Projects could not be loaded. Open Projects to try again.")}</p>}
    {projects.data && (projects.data.data.length
      ? <ul className="dashboard-rows dashboard-rows--projects">{projects.data.data.slice(0, 3).map(project => <li key={project.projectId}>
        <a className="dashboard-row dashboard-row--project" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>
          <span className="dashboard-row__lead"><span className="dashboard-dot dashboard-dot--success" aria-hidden="true" /><bdi className="dashboard-row__title">{project.name}</bdi></span>
          <span className="dashboard-row__link" aria-hidden="true">{t("Open Project")}<Symbol name="arrowForward" size={15} /></span>
        </a>
      </li>)}</ul>
      : <p className="dashboard-empty">{t("No active Projects yet.")}</p>)}
  </Card>
}

// 02 · Executive Dashboard (default Manager presentation).
function ExecutiveDashboard({ auth, read, name, toolbar, state }) {
  const metrics = metricMap(read)
  const counts = countsOf(read.data?.metrics ?? [])
  const projects = useActiveProjects(auth.request)
  const pending = metrics.get('pendingApprovals')
  return <>
    <section className="dashboard-hero" aria-labelledby="dashboard-greeting">
      <HeroPattern />
      <div className="dashboard-hero__grid">
        <div className="dashboard-hero__intro">
          <p className="dashboard-eyebrow">{t("Manager Workspace · Operational Overview")}</p>
          <Greeting name={name} />
          {read.data && <p className="dashboard-hero__lead"><ManagerSentence metrics={metrics} /></p>}
        </div>
        {read.data && <dl className="dashboard-hero__metrics" aria-label={t("Dashboard totals")}>
          <HeroMetric metric={metrics.get('activeProjects')} />
          <HeroMetric metric={pending} accent />
          <HeroMetric metric={metrics.get('openRfqs')} />
          <HeroMetric metric={metrics.get('ordersAwaitingFulfillment')} />
        </dl>}
      </div>
      {read.data && <dl className="dashboard-stages" aria-label={t("Procurement stages")}>
        {[['approvedRequests'], ['openRfqs'], ['ordersAwaitingFulfillment', true], ['inTransitShipments']].map(([key, accent]) => metrics.get(key) && <div key={key} className={`dashboard-metric dashboard-stage${accent ? ' dashboard-stage--accent' : ''}`}>
          <dt>{t(metrics.get(key).label)}</dt><dd>{formatNumber(metrics.get(key).count)}</dd>
        </div>)}
      </dl>}
    </section>
    {toolbar}
    {state}
    {read.data && <div className="dashboard-grid dashboard-grid--executive">
      <div className="dashboard-column">
        <Card id="dashboard-attention" title={t("Requires Your Attention")} subtitle={t("Material Requests awaiting eligible Manager decisions.")}
          aside={<CountPill>{t('{count} Pending', { count: formatNumber(pending?.count ?? 0) })}</CountPill>}>
          <DecisionRows rows={read.data.preview} />
        </Card>
        {hasTaskCounts(counts) && <Card id="dashboard-tasks" title={t("Task Operations")} subtitle={t("Distribution across authorized project task states.")}
          aside={<CountPill tone="error" icon="schedule">{t('{count} Overdue Tasks', { count: formatNumber(counts.get('overdueTasks') ?? 0) })}</CountPill>}>
          <TaskBar counts={counts} />
        </Card>}
      </div>
      <div className="dashboard-column">
        <Card id="dashboard-procurement" title={t("Procurement Overview")} aside={<span className="dashboard-mono">{t("Aggregate Counts")}</span>}>
          <dl className="dashboard-tiles dashboard-tiles--3">
            <MetricTile metric={metrics.get('approvedRequests')} />
            <MetricTile metric={metrics.get('openRfqs')} />
            <MetricTile metric={metrics.get('ordersAwaitingFulfillment')} label={t("Awaiting POs")} />
          </dl>
        </Card>
        <DeliveryOperations metrics={metrics} />
        <ActiveProjectList projects={projects} completed={metrics.get('completedProjects')?.count} />
      </div>
    </div>}
  </>
}

function DeliveryOperations({ metrics, title = 'Delivery Operations', link = 'Deliveries Workspace' }) {
  return <Card id="dashboard-deliveries" title={t(title)} aside={<a className="dashboard-link" href="/deliveries" onClick={followLink}><span>{t(link)}</span><Symbol name="arrowForward" size={16} /></a>}>
    <dl className="dashboard-tiles dashboard-tiles--2">
      <MetricTile metric={metrics.get('inTransitShipments')} tone="outline"><Symbol name="localShipping" size={24} className="dashboard-tile__icon" /></MetricTile>
      <MetricTile metric={metrics.get('overdueShipments')} tone="error"><Symbol name="warning" size={24} className="dashboard-tile__icon" /></MetricTile>
    </dl>
  </Card>
}

// Exploration A · Asymmetric Executive Command Center.
function CommandCenter({ auth, read, toolbar, state }) {
  const metrics = metricMap(read)
  const counts = countsOf(read.data?.metrics ?? [])
  const projects = useActiveProjects(auth.request)
  const pending = metrics.get('pendingApprovals')?.count ?? 0
  const featured = projects.data?.data[0]
  const reviewHref = read.data?.preview[0]?.href ?? '/projects'
  return <>
    <div className="dashboard-command">
      <section className="dashboard-hero dashboard-hero--command" aria-labelledby="dashboard-command-title">
        <HeroPattern variant="command" />
        <div className="dashboard-hero__intro">
          <p className="dashboard-eyebrow">{t('Executive Command · {name}', { name: auth.current.user.fullName })}</p>
          <h1 className="dashboard-hero__title" id="dashboard-command-title">{t("Operational Command")}</h1>
          {read.data && <p className="dashboard-hero__lead">{t('{projects} active projects, {rfqs} open RFQs, and {pending} Material Requests queued for Manager decision.', { projects: formatNumber(metrics.get('activeProjects')?.count ?? 0), rfqs: formatNumber(metrics.get('openRfqs')?.count ?? 0), pending: formatNumber(pending) })}</p>}
        </div>
        <div className="dashboard-hero__actions">
          <a className="dashboard-button dashboard-button--accent" href={reviewHref} onClick={followLink}>{t('Review {count} Approvals', { count: formatNumber(pending) })}</a>
          <a className="dashboard-button dashboard-button--ghost" href="/projects" onClick={followLink}>{t("Open Projects")}</a>
        </div>
      </section>
      {read.data && <dl className="dashboard-tower" aria-label={t("Dashboard totals")}>
        <MetricTile metric={metrics.get('activeProjects')}><span className="dashboard-tile__note">{t('{count} Completed', { count: formatNumber(metrics.get('completedProjects')?.count ?? 0) })}</span></MetricTile>
        <MetricTile metric={metrics.get('pendingApprovals')} tone="attention"><span className="dashboard-tile__note">{t("Action Needed")}</span></MetricTile>
        <MetricTile metric={metrics.get('openRfqs')}><span className="dashboard-tile__note">{t('{count} Approved Req.', { count: formatNumber(metrics.get('approvedRequests')?.count ?? 0) })}</span></MetricTile>
        <MetricTile metric={metrics.get('ordersAwaitingFulfillment')}><span className="dashboard-tile__note">{t("Purchase Orders")}</span></MetricTile>
      </dl>}
    </div>
    {toolbar}
    {state}
    {read.data && <div className="dashboard-grid dashboard-grid--command">
      <Card id="dashboard-queue" title={t("Approval Attention Queue")} aside={<CountPill>{t('{count} Pending', { count: formatNumber(pending) })}</CountPill>}>
        <DecisionRows rows={read.data.preview} compact />
      </Card>
      <div className="dashboard-column">
        {hasTaskCounts(counts) && <Card id="dashboard-tasks" title={t("Task-State Distribution")} aside={<CountPill tone="error" icon="schedule">{t('{count} Overdue', { count: formatNumber(counts.get('overdueTasks') ?? 0) })}</CountPill>}>
          <TaskBar counts={counts} legend="inline" />
        </Card>}
        <DeliveryOperations metrics={metrics} title="Shipment Indicators" link="Deliveries" />
      </div>
      <section className="dashboard-card dashboard-featured" aria-labelledby="dashboard-featured">
        <div className="dashboard-featured__media">
          {featured && <ProjectCover projectId={featured.projectId} className="dashboard-project__image" sizes="(max-width: 1023px) 100vw, 320px" />}
          {featured && <span className="dashboard-status dashboard-status--active">{t("Active")}</span>}
        </div>
        <div className="dashboard-featured__body">
          <div><p className="dashboard-mono">{t("Featured Active Site")}</p><h2 id="dashboard-featured">{featured ? <bdi>{featured.name}</bdi> : t("No active Projects yet.")}</h2></div>
          {featured && <a className="dashboard-button dashboard-button--primary" href={`/projects/${featured.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: featured.name })}>{t("Open Workspace")}</a>}
        </div>
      </section>
    </div>}
  </>
}

// Exploration C · Site-First Visual Workspace.
function SiteFirst({ auth, read, toolbar, state }) {
  const metrics = metricMap(read)
  const counts = countsOf(read.data?.metrics ?? [])
  const projects = useActiveProjects(auth.request)
  const pending = metrics.get('pendingApprovals')?.count ?? 0
  return <>
    <header className="dashboard-heading">
      <div>
        <p className="dashboard-eyebrow dashboard-eyebrow--muted">{t('{name} · Manager Workspace', { name: auth.current.user.fullName })}</p>
        <h1 className="dashboard-heading__title">{t("Active Construction Projects")}</h1>
      </div>
      <a className="dashboard-link" href="/projects" onClick={followLink}><span>{t("View Full Portfolio")}</span><Symbol name="arrowForward" size={16} /></a>
    </header>
    {toolbar}
    <section className="dashboard-project-grid" aria-label={t("Authorized projects")}>
      {projects.status === 'loading' && Array.from({ length: 4 }, (_, index) => <span key={index} className="dashboard-project bp-skeleton" aria-hidden="true" />)}
      {projects.status === 'error' && <p className="dashboard-empty">{t("Projects could not be loaded. Open Projects to try again.")}</p>}
      {projects.data?.data.map(project => <ProjectCard key={project.projectId} project={project} />)}
      {projects.data && !projects.data.data.length && <p className="dashboard-empty">{t("No active Projects yet.")}</p>}
    </section>
    {state}
    {read.data && <div className="dashboard-grid dashboard-grid--site">
      <Card id="dashboard-decisions" title={t("Pending Material Request Decisions")} aside={<CountPill>{t('{count} Pending', { count: formatNumber(pending) })}</CountPill>}>
        <DecisionRows rows={read.data.preview} />
      </Card>
      <div className="dashboard-column">
        <dl className="dashboard-band" aria-label={t("Operational counts")}>
          {[['openRfqs'], ['ordersAwaitingFulfillment', false, 'Awaiting POs'], ['overdueTasks', true]].map(([key, accent, label]) => metrics.get(key) && <div key={key} className={`dashboard-metric dashboard-band__item${accent ? ' dashboard-band__item--accent' : ''}`}>
            <dt>{label ? t(label) : t(metrics.get(key).label)}</dt><dd>{formatNumber(metrics.get(key).count)}</dd>
          </div>)}
        </dl>
        <DeliveryOperations metrics={metrics} title="Delivery Indicators" link="Deliveries" />
        {hasTaskCounts(counts) && <Card id="dashboard-tasks" title={t("Task Operations")}><TaskBar counts={counts} legend="inline" /></Card>}
      </div>
    </div>}
  </>
}

// Exploration B · Procurement Matrix (Procurement Officer dashboard).
function ProcurementMatrix({ auth, read, toolbar, state }) {
  const metrics = metricMap(read)
  const rows = read.data?.preview ?? []
  const [selected, select] = useState(null)
  const details = useRfqDetails(auth.request, rows)
  const current = rows.find(row => row.href === selected) ?? rows[0]
  return <>
    <header className="dashboard-heading">
      <div>
        <p className="dashboard-eyebrow dashboard-eyebrow--muted">{t('{name} · Procurement Operations', { name: auth.current.user.fullName })}</p>
        <h1 className="dashboard-heading__title">{t("Procurement Matrix")}</h1>
      </div>
      <span className="dashboard-mono">{t("Ordered by Submission Deadline")}</span>
    </header>
    {toolbar}
    {state}
    {read.data && <>
      <dl className="dashboard-matrix-metrics" aria-label={t("Procurement metrics")}>
        {['approvedRequests', 'draftRfqs', 'openRfqs', 'submittedQuotations', 'issuedOrders', 'ordersAwaitingFulfillment'].map(key =>
          <MetricTile key={key} metric={metrics.get(key)} tone={key === 'openRfqs' ? 'dark' : ''} />)}
      </dl>
      <div className="dashboard-grid dashboard-grid--matrix">
        <Card id="dashboard-rfqs" title={t("Open RFQs by Deadline")} aside={<span className="dashboard-mono">{t('Top {shown} of {total}', { shown: formatNumber(rows.length), total: formatNumber(metrics.get('openRfqs')?.count ?? rows.length) })}</span>}>
          {rows.length ? <ul className="dashboard-rfq-list">
            {rows.map(row => {
              const detail = details[row.href]
              const active = row === current
              return <li key={row.href}><button type="button" className={`dashboard-rfq${active ? ' dashboard-rfq--active' : ''}`} aria-pressed={active} onClick={() => select(row.href)}>
                <span className="dashboard-rfq__text">
                  <span className="dashboard-rfq__meta"><RfqStatus detail={detail} />{detail?.currencyCode && <span className="dashboard-mono">{detail.currencyCode}</span>}</span>
                  <bdi className="dashboard-row__title">{row.title}</bdi>
                </span>
                <span className="dashboard-rfq__deadline"><span>{t("Deadline")}</span><RfqDeadline detail={detail} /></span>
              </button></li>
            })}
          </ul> : <p className="dashboard-empty">{t("No open RFQs with a future deadline.")}</p>}
        </Card>
        {current && <RfqInspector row={current} detail={details[current.href]} />}
      </div>
    </>}
  </>
}

const rfqStatusLabels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled' }
function RfqStatus({ detail }) {
  if (!detail?.status) return <span className="dashboard-status dashboard-status--pending">{t("Open")}</span>
  return <span className={`dashboard-status dashboard-status--${detail.status === 'ISSUED' ? 'active' : 'neutral'}`}>{t(rfqStatusLabels[detail.status])}</span>
}
const deadlineFormat = localDateFormat({ dateStyle: 'medium' })
function RfqDeadline({ detail }) {
  return detail?.submissionDeadline ? <time className="dashboard-mono dashboard-mono--strong" dateTime={detail.submissionDeadline}>{deadlineFormat.format(new Date(detail.submissionDeadline))}</time>
    : <span className="dashboard-mono" aria-hidden="true">—</span>
}

function RfqInspector({ row, detail }) {
  const id = row.href.slice('/rfqs/'.length)
  return <aside className="dashboard-card dashboard-inspector" aria-labelledby="dashboard-inspector-title">
    <div className="dashboard-inspector__top"><span className="dashboard-mono">{t("Selected RFQ")}</span><RfqStatus detail={detail} /></div>
    <h2 id="dashboard-inspector-title" className="dashboard-inspector__title"><bdi>{row.title}</bdi></h2>
    <dl className="dashboard-inspector__facts">
      <div><dt>{t("Currency")}</dt><dd className="dashboard-mono dashboard-mono--strong">{detail?.currencyCode ?? '—'}</dd></div>
      <div><dt>{t("Submission Deadline")}</dt><dd><RfqDeadline detail={detail} /></dd></div>
    </dl>
    {detail === null && <p className="dashboard-empty">{t("RFQ details could not be loaded. Open the RFQ workspace to try again.")}</p>}
    <p className="dashboard-inspector__hint">{t("Open the full RFQ workspace to inspect material lines, source Material Request Item allocations, and invited supplier quotations.")}</p>
    <div className="dashboard-inspector__actions">
      <a className="dashboard-button dashboard-button--primary" href={row.href} onClick={followLink}>{t("Open RFQ Workspace")}</a>
      <a className="dashboard-button dashboard-button--outline" href={`/rfqs/${id}/quotation-comparison`} onClick={followLink}>{t("Compare Quotations")}</a>
    </div>
  </aside>
}

// Status, currency and deadline for the (at most five) previewed RFQs, read through the existing RFQ detail API.
function useRfqDetails(request, rows) {
  const api = useMemo(() => createRfqApi(request), [request])
  const key = rows.map(row => row.href).join('|')
  // Results are tagged with the preview they belong to, so a refreshed preview never shows stale details.
  const [state, setState] = useState({ key: null, values: {} })
  useEffect(() => {
    const controller = new AbortController()
    const hrefs = key ? key.split('|') : []
    const store = (href, value) => setState(previous => ({ key, values: { ...(previous.key === key ? previous.values : {}), [href]: value } }))
    hrefs.forEach(href => api.buyerDetail(href.slice('/rfqs/'.length), controller.signal).then(
      ({ rfq }) => { if (!controller.signal.aborted) store(href, rfq) },
      error => { if (!controller.signal.aborted && error.name !== 'AbortError') store(href, null) }))
    return () => controller.abort()
  }, [api, key])
  const details = state.key === key ? state.values : {}
  return details
}

// Site Engineer and Supplier dashboards in the same visual language (not part of the seven reference screens).
const leadKeys = {
  SITE_ENGINEER: ['activeProjects', 'overdueTasks', 'pendingRequests', 'pendingReceivingLines'],
  SUPPLIER: ['openInvitations', 'draftQuotations', 'issuedOrders', 'inTransitShipments'],
}
function RoleOverview({ read, view, name, toolbar, state, role }) {
  const metrics = read.data?.metrics ?? []
  const counts = countsOf(metrics)
  const lead = metrics.filter(metric => leadKeys[role].includes(metric.key))
  const rest = metrics.filter(metric => !leadKeys[role].includes(metric.key) && !['tasksNotStarted', 'tasksInProgress', 'tasksCompleted'].includes(metric.key))
  return <>
    <section className="dashboard-hero" aria-labelledby="dashboard-greeting">
      <HeroPattern />
      <div className="dashboard-hero__grid">
        <div className="dashboard-hero__intro">
          <p className="dashboard-eyebrow">{t('{workspace} · Operational Overview', { workspace: t(workspaceNames[role]) })}</p>
          <Greeting name={name} />
          <p className="dashboard-hero__lead">{t(view.scope)}</p>
        </div>
        {read.data && <dl className="dashboard-hero__metrics" aria-label={t("Dashboard totals")}>
          {lead.map(metric => <HeroMetric key={metric.key} metric={metric} accent={/pending|overdue|open/i.test(metric.key)} />)}
        </dl>}
      </div>
    </section>
    {toolbar}
    {state}
    {read.data && <div className="dashboard-grid dashboard-grid--executive">
      <div className="dashboard-column">
        <Card id="dashboard-preview" title={t(view.preview.title)} aside={<CountPill tone="neutral">{formatNumber(read.data.preview.length)}</CountPill>}>
          <PreviewRows rows={read.data.preview} />
        </Card>
        {hasTaskCounts(counts) && <Card id="dashboard-tasks" title={t("Task Operations")} subtitle={t("Distribution across authorized project task states.")}
          aside={counts.has('overdueTasks') && <CountPill tone="error" icon="schedule">{t('{count} Overdue Tasks', { count: formatNumber(counts.get('overdueTasks')) })}</CountPill>}>
          <TaskBar counts={counts} />
        </Card>}
      </div>
      <div className="dashboard-column">
        {rest.length > 0 && <Card id="dashboard-counts" title={t("Operational counts")} aside={<span className="dashboard-mono">{t("Aggregate Counts")}</span>}>
          <dl className="dashboard-tiles dashboard-tiles--2">{rest.map(metric => <MetricTile key={metric.key} metric={metric} tone={/overdue|rejected/i.test(metric.key) ? 'error' : ''} />)}</dl>
        </Card>}
        <DashboardLinks role={role} metrics={metrics} />
      </div>
    </div>}
  </>
}

function DashboardLinks({ role, metrics }) {
  const supplier = role === 'SUPPLIER'
  const canSeeInvitations = metrics.some(metric => metric.key === 'issuedInvitations' && metric.count > 0)
  const links = supplier
    ? [canSeeInvitations && ['/supplier/rfqs', 'RFQ invitations', 'requestQuote'], ['/supplier/purchase-orders', 'Purchase orders', 'receiptLong'], ['/supplier/deliveries', 'Shipments', 'localShipping']]
    : [['/projects', 'Projects and material requests', 'apartment'], ['/deliveries', 'Deliveries', 'localShipping']]
  return <nav aria-label={t("Dashboard shortcuts")} className="dashboard-card dashboard-shortcuts">
    <h2>{t("Quick navigation")}</h2>
    <ul>{links.filter(Boolean).map(([href, label, icon]) => <li key={href}><a href={href} onClick={followLink}><Symbol name={icon} size={20} /><span>{t(label)}</span><Symbol name="arrowForward" size={16} /></a></li>)}</ul>
  </nav>
}
