import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice } from '../project-management/ProjectControls.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { dashboardRoles, dashboardViews, readDashboard } from './dashboardApi.js'
import './dashboard.css'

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
        <button type="button" className="auth-secondary" onClick={read.reload} disabled={read.status === 'loading'}>Refresh dashboard</button>
      </div>
    </header>
    {read.status === 'loading' && <div className="project-panel dashboard-state"><ProjectLoading label="dashboard" /></div>}
    {read.error && <div className="project-panel dashboard-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
    {read.data && <>
      {read.data.metrics.every(metric => metric.count === 0) && <ProjectNotice>No activity in this view yet.</ProjectNotice>}
      <dl className="dashboard-metrics" aria-label="Dashboard totals">
        {read.data.metrics.map(({ key, label, count, description }) => <div className="project-panel dashboard-metric" key={key}>
          <dt>{label}</dt>
          <dd>
            <strong>{count.toLocaleString()}</strong>
            {description && <span>{description}</span>}
          </dd>
        </div>)}
      </dl>
      <DashboardLinks role={role} metrics={read.data.metrics} />
      <section className="project-panel" aria-labelledby="dashboard-preview">
        <h2 id="dashboard-preview">{view.preview.title}</h2>
        {read.data.preview.length ? <ul className="dashboard-preview">
          {read.data.preview.map(row => <li key={row.href}><a className="project-text-link" href={row.href} onClick={followLink}>{row.title}</a></li>)}
        </ul> : <p className="project-hint">No records to show.</p>}
      </section>
    </>}
  </section>
}

function DashboardLinks({ role, metrics }) {
  const supplier = role === 'SUPPLIER'
  const canSeeInvitations = metrics.some(metric => metric.key === 'issuedInvitations' && metric.count > 0)
  return <nav aria-label="Dashboard shortcuts" className="project-actions dashboard-shortcuts">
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
