import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice } from '../project-management/ProjectControls.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { Icon } from '../../components/Icon.jsx'
import { RoleBanner } from '../../components/RoleBanner.jsx'
import { dashboardRoles, dashboardViews, readDashboard } from './dashboardApi.js'
import './dashboard.css'
import { formatNumber, t } from '../../i18n/i18n.js'

// Presentation-only mapping of existing metric keys to Stitch card icons and tones.
const metricIcon = key => /overdue/i.test(key) ? 'clock' : /project/i.test(key) ? 'building' : /task/i.test(key) ? 'clipboardCheck'
  : /rfq|invitation/i.test(key) ? 'rfq' : /quotation/i.test(key) ? 'briefcase' : /order/i.test(key) ? 'orders'
  : /receiving/i.test(key) ? 'warehouse' : /shipment/i.test(key) ? 'delivery' : /approval|request/i.test(key) ? 'package' : 'activity'
// Metrics that need someone to act, with the existing destination where that work is done.
const attentionKeys = {
  overdueTasks: '/projects', pendingApprovals: '/projects', returnedRequests: '/projects', rejectedRequests: '/projects',
  overdueShipments: '/deliveries', pendingReceivingLines: '/deliveries',
}
const metricTone = key => /overdue|rejected/i.test(key) ? ' dashboard-metric--error' : /pending|returned|awaiting/i.test(key) ? ' dashboard-metric--warning' : ''
const taskKeys = [
  ['tasksNotStarted', 'Tasks not started', 'neutral'],
  ['tasksInProgress', 'Tasks in progress', 'primary'],
  ['tasksCompleted', 'Completed tasks', 'success'],
]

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

function DashboardView({ auth: { request, retry }, roles, role, onSelectRole }) {
  const view = dashboardViews[role]
  const load = useCallback(signal => readDashboard(request, role, signal), [request, role])
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const read = useProjectRead(load, null, onError)

  return <section className="projects-page dashboard-page">
    <header className="dashboard-header">
      <RoleBanner role={role}>
        <h1>{t('{role} dashboard', { role: t(view.label) })}</h1>
        <p>{t(view.scope)}</p>
      </RoleBanner>
      <div className="project-actions dashboard-toolbar">
        {roles.length > 1 && <div className="project-field">
          <label htmlFor="dashboard-role">{t("Dashboard view")}</label>
          <select id="dashboard-role" value={role} onChange={event => onSelectRole(event.target.value)}>
            {roles.map(value => <option key={value} value={value}>{t(dashboardViews[value].label)}</option>)}
          </select>
        </div>}
        <button type="button" className="auth-secondary" onClick={read.reload} disabled={read.status === 'loading'}><Icon name="refresh" size={18} />{t("Refresh dashboard")}</button>
      </div>
    </header>
    {read.status === 'loading' && <>
      <div className="project-panel dashboard-state"><ProjectLoading label={t("dashboard")} /></div>
      <div className="dashboard-metrics dashboard-skeleton" aria-hidden="true">{Array.from({ length: 4 }, (_, index) => <span className="project-panel bp-skeleton" key={index} />)}</div>
    </>}
    {read.error && <div className="project-panel dashboard-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
    {read.data && <>
      {read.data.metrics.every(metric => metric.count === 0) && <ProjectNotice>{t("No activity in this view yet.")}</ProjectNotice>}
      <dl className="dashboard-metrics" aria-label={t("Dashboard totals")}>
        {read.data.metrics.map(({ key, label, count, description }) => <div className={`project-panel dashboard-metric${metricTone(key)}`} key={key}>
          <dt><span>{t(label)}</span><Icon name={metricIcon(key)} size={18} /></dt>
          <dd>
            <strong>{formatNumber(count)}</strong>
            {description && <span>{t(description)}</span>}
          </dd>
        </div>)}
      </dl>
      <AttentionList metrics={read.data.metrics} supplier={role === 'SUPPLIER'} />
      <TaskDistribution metrics={read.data.metrics} />
      <div className="dashboard-columns">
        <section className="project-panel dashboard-list" aria-labelledby="dashboard-preview">
          <header className="dashboard-list__header"><h2 id="dashboard-preview">{t(view.preview.title)}</h2><span className="dashboard-count">{read.data.preview.length}</span></header>
          {read.data.preview.length ? <ul className="dashboard-preview">
            {read.data.preview.map(row => <li key={row.href}><a className="project-text-link" href={row.href} onClick={followLink}><bdi>{row.title}</bdi><Icon name="chevronRight" size={16} className="directional-arrow" /></a></li>)}
          </ul> : <p className="project-hint dashboard-empty">{t("No records to show.")}</p>}
        </section>
        <DashboardLinks role={role} metrics={read.data.metrics} />
      </div>
    </>}
  </section>
}

function AttentionList({ metrics, supplier }) {
  const items = metrics.filter(metric => metric.count > 0 && Object.hasOwn(attentionKeys, metric.key))
  if (!items.length) return null
  return <section className="project-panel dashboard-attention" aria-labelledby="dashboard-attention">
    <header className="dashboard-list__header"><h2 id="dashboard-attention"><Icon name="alertCircle" size={18} />{t("Needs attention")}</h2></header>
    <ul>{items.map(({ key, label, count }) => <li key={key}>
      <a href={(supplier ? '/supplier' : '') + attentionKeys[key]} onClick={followLink}>
        <Icon name={metricIcon(key)} size={18} /><span>{t(label)}</span><strong>{formatNumber(count)}</strong><Icon name="chevronRight" size={16} className="directional-arrow" />
      </a>
    </li>)}</ul>
  </section>
}

function TaskDistribution({ metrics }) {
  const counts = new Map(metrics.map(metric => [metric.key, metric.count]))
  if (!taskKeys.every(([key]) => counts.has(key))) return null
  const total = taskKeys.reduce((sum, [key]) => sum + counts.get(key), 0)
  const summary = taskKeys.map(([key, label]) => `${formatNumber(counts.get(key))} ${t(label).toLowerCase()}`).join(', ')
  return <section className="project-panel dashboard-tasks" aria-labelledby="dashboard-tasks">
    <header className="dashboard-list__header"><h2 id="dashboard-tasks">{t("Task status distribution")}</h2><span className="dashboard-hint">{t('{count} total tasks', { count: formatNumber(total) })}</span></header>
    <div className="dashboard-tasks__bar" role="img" aria-label={t('Task counts: {summary}', { summary })}>
      {total > 0 && taskKeys.map(([key, , tone]) => counts.get(key) > 0 && <span key={key} className={`dashboard-tasks__segment dashboard-tasks__segment--${tone}`} style={{ flexGrow: counts.get(key) }} />)}
    </div>
    <ul className="dashboard-tasks__legend" aria-hidden="true">
      {taskKeys.map(([key, label, tone]) => <li key={key}><span className={`dashboard-tasks__swatch dashboard-tasks__segment--${tone}`} />{t(label)}<strong>{formatNumber(counts.get(key))}</strong></li>)}
    </ul>
  </section>
}

function DashboardLinks({ role, metrics }) {
  const supplier = role === 'SUPPLIER'
  const canSeeInvitations = metrics.some(metric => metric.key === 'issuedInvitations' && metric.count > 0)
  return <nav aria-label={t("Dashboard shortcuts")} className="project-panel dashboard-shortcuts">
    <h2>{t("Quick navigation")}</h2>
    {supplier ? <>
      {canSeeInvitations && <a href="/supplier/rfqs" onClick={followLink}>{t("RFQ invitations")}</a>}
      <a href="/supplier/purchase-orders" onClick={followLink}>{t("Purchase orders")}</a>
      <a href="/supplier/deliveries" onClick={followLink}>{t("Shipments")}</a>
    </> : <>
      <a href="/projects" onClick={followLink}>{t("Projects and material requests")}</a>
      {role !== 'SITE_ENGINEER' && <a href="/purchase-orders" onClick={followLink}>{t("Purchase orders")}</a>}
      <a href="/deliveries" onClick={followLink}>{t("Deliveries")}</a>
    </>}
  </nav>
}
