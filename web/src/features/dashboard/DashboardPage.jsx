import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice } from '../project-management/ProjectControls.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { Icon } from '../../components/Icon.jsx'
import { dashboardRoles, dashboardViews, readDashboard } from './dashboardApi.js'
import './dashboard.css'

// Presentation-only mapping of existing metric keys to Stitch card icons and tones.
const metricIcon = key => /project/i.test(key) ? 'projects' : /task/i.test(key) ? 'dashboard' : /rfq|invitation|quotation/i.test(key) ? 'rfq'
  : /order/i.test(key) ? 'orders' : /shipment|receiving/i.test(key) ? 'delivery' : 'catalog'
const metricTone = key => /overdue|rejected/i.test(key) ? ' dashboard-metric--error' : /pending|returned|awaiting/i.test(key) ? ' dashboard-metric--warning' : ''
const taskKeys = [['tasksNotStarted', 'Tasks not started', 'neutral'], ['tasksInProgress', 'Tasks in progress', 'primary'], ['tasksCompleted', 'Completed tasks', 'success'], ['overdueTasks', 'Overdue tasks', 'error']]

export function DashboardPage({ auth }) {
  const roles = dashboardRoles(auth.current.user)
  const [selectedRole, selectRole] = useState(roles[0])
  const role = roles.includes(selectedRole) ? selectedRole : roles[0]
  if (!role) return <section className="projects-page">
    <h1>Dashboard</h1>
    <ProjectNotice>This dashboard is unavailable to your account.</ProjectNotice>
  </section>
  return <DashboardView auth={auth} roles={roles} role={role} onSelectRole={selectRole} />
}

function DashboardView({ auth: { request, retry }, roles, role, onSelectRole }) {
  const view = dashboardViews[role]
  const load = useCallback(signal => readDashboard(request, role, signal), [request, role])
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const read = useProjectRead(load, null, onError)

  return <section className="projects-page dashboard-page">
    <header className="project-page-header">
      <div>
        <h1>{view.label} dashboard</h1>
        <p>{view.scope}</p>
      </div>
      <div className="project-actions">
        {roles.length > 1 && <div className="project-field">
          <label htmlFor="dashboard-role">Dashboard view</label>
          <select id="dashboard-role" value={role} onChange={event => onSelectRole(event.target.value)}>
            {roles.map(value => <option key={value} value={value}>{dashboardViews[value].label}</option>)}
          </select>
        </div>}
        <button type="button" className="auth-secondary" onClick={read.reload} disabled={read.status === 'loading'}><svg className="bp-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" aria-hidden="true" focusable="false"><path d="M20 12a8 8 0 1 1-2.34-5.66L20 8.5" /><path d="M20 3.5v5h-5" /></svg>Refresh dashboard</button>
      </div>
    </header>
    {read.status === 'loading' && <div className="project-panel dashboard-state"><ProjectLoading label="dashboard" /></div>}
    {read.error && <div className="project-panel dashboard-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
    {read.data && <>
      {read.data.metrics.every(metric => metric.count === 0) && <ProjectNotice>No activity in this view yet.</ProjectNotice>}
      <dl className="dashboard-metrics" aria-label="Dashboard totals">
        {read.data.metrics.map(({ key, label, count, description }) => <div className={`project-panel dashboard-metric${metricTone(key)}`} key={key}>
          <dt><span>{label}</span><Icon name={metricIcon(key)} size={18} /></dt>
          <dd>
            <strong>{count.toLocaleString()}</strong>
            {description && <span>{description}</span>}
          </dd>
        </div>)}
      </dl>
      <TaskDistribution metrics={read.data.metrics} />
      <div className="dashboard-columns">
        <section className="project-panel dashboard-list" aria-labelledby="dashboard-preview">
          <header className="dashboard-list__header"><h2 id="dashboard-preview">{view.preview.title}</h2><span className="dashboard-count">{read.data.preview.length}</span></header>
          {read.data.preview.length ? <ul className="dashboard-preview">
            {read.data.preview.map(row => <li key={row.href}><a className="project-text-link" href={row.href} onClick={followLink}><span>{row.title}</span><Icon name="chevronRight" size={16} /></a></li>)}
          </ul> : <p className="project-hint dashboard-empty">No records to show.</p>}
        </section>
        <DashboardLinks role={role} metrics={read.data.metrics} />
      </div>
    </>}
  </section>
}

function TaskDistribution({ metrics }) {
  const counts = new Map(metrics.map(metric => [metric.key, metric.count]))
  if (!taskKeys.every(([key]) => counts.has(key))) return null
  const total = taskKeys.reduce((sum, [key]) => sum + counts.get(key), 0)
  const summary = taskKeys.map(([key, label]) => `${counts.get(key).toLocaleString()} ${label.toLowerCase()}`).join(', ')
  return <section className="project-panel dashboard-tasks" aria-labelledby="dashboard-tasks">
    <header className="dashboard-list__header"><h2 id="dashboard-tasks">Task status distribution</h2><span className="dashboard-hint">{total.toLocaleString()} total tasks</span></header>
    <div className="dashboard-tasks__bar" role="img" aria-label={`Task counts: ${summary}`}>
      {total > 0 && taskKeys.map(([key, , tone]) => counts.get(key) > 0 && <span key={key} className={`dashboard-tasks__segment dashboard-tasks__segment--${tone}`} style={{ flexGrow: counts.get(key) }} />)}
    </div>
    <ul className="dashboard-tasks__legend" aria-hidden="true">
      {taskKeys.map(([key, label, tone]) => <li key={key} className={tone === 'error' ? 'dashboard-tasks__legend--error' : undefined}><span className={`dashboard-tasks__swatch dashboard-tasks__segment--${tone}`} />{label}<strong>{counts.get(key).toLocaleString()}</strong></li>)}
    </ul>
  </section>
}

function DashboardLinks({ role, metrics }) {
  const supplier = role === 'SUPPLIER'
  const canSeeInvitations = metrics.some(metric => metric.key === 'issuedInvitations' && metric.count > 0)
  return <nav aria-label="Dashboard shortcuts" className="project-panel dashboard-shortcuts">
    <h2>Quick navigation</h2>
    {supplier ? <>
      {canSeeInvitations && <a href="/supplier/rfqs" onClick={followLink}>RFQ invitations</a>}
      <a href="/supplier/purchase-orders" onClick={followLink}>Purchase orders</a>
      <a href="/supplier/deliveries" onClick={followLink}>Shipments</a>
    </> : <>
      <a href="/projects" onClick={followLink}>Projects and material requests</a>
      {role !== 'SITE_ENGINEER' && <a href="/purchase-orders" onClick={followLink}>Purchase orders</a>}
      <a href="/deliveries" onClick={followLink}>Deliveries</a>
    </>}
  </nav>
}
