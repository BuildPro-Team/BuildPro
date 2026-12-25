import { useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { createProjectApi } from '../project-management/projectApi.js'
import { projectIdPattern } from '../project-management/projectValidation.js'
import { createTaskApi } from '../task-management/taskApi.js'
import { createMaterialRequestApi, createMaterialRequestApprovalApi } from '../material-requests/materialRequestApi.js'
import { createDeliveryApi } from '../delivery-receiving/deliveryApi.js'
import { t } from '../../i18n/i18n.js'
import { SiteTasksPage } from './SiteTasksPage.jsx'
import { TaskExecutionPage } from './TaskExecutionPage.jsx'
import { SiteRequestsPage } from './SiteRequestsPage.jsx'
import { RequestBuilderPage } from './RequestBuilderPage.jsx'
import { RequestTrackingPage } from './RequestTrackingPage.jsx'
import { SiteReceivingPage } from './SiteReceivingPage.jsx'
import { ReceivingInspectionPage } from './ReceivingInspectionPage.jsx'
import './site-workspace.css'

// Route adapters for Site-Engineer-only sessions. They build the existing feature API clients; the server still
// authorizes every call and these screens only offer writes the API exposes to the assigned engineer.
function useApis(request) {
  return useMemo(() => ({
    projects: createProjectApi(request),
    tasks: createTaskApi(request),
    requests: { ...createMaterialRequestApi(request), ...createMaterialRequestApprovalApi(request) },
    deliveries: createDeliveryApi(request),
  }), [request])
}
const valid = (...ids) => ids.every(id => id === undefined || projectIdPattern.test(id))
function Invalid() {
  return <section className="aw-page"><h1 tabIndex={-1}>{t('Page unavailable')}</h1><a className="aw-text-link" href="/projects" onClick={followLink}>{t('Back to Projects')}</a></section>
}

export function SiteProjectArea({ auth, projectId, area }) {
  const apis = useApis(auth.request)
  if (!valid(projectId)) return <Invalid />
  return area === 'tasks'
    ? <SiteTasksPage key={projectId} api={apis.tasks} projects={apis.projects} projectId={projectId} user={auth.current.user} />
    : <SiteRequestsPage key={projectId} api={apis.requests} tasks={apis.tasks} projects={apis.projects} projectId={projectId} user={auth.current.user} />
}

export function SiteTaskRoute({ auth, taskId }) {
  const apis = useApis(auth.request)
  if (!valid(taskId)) return <Invalid />
  return <TaskExecutionPage key={taskId} api={apis.tasks} projects={apis.projects} catalog={apis.requests} taskId={taskId.toLowerCase()} user={auth.current.user} />
}

export function SiteRequestRoute({ auth, requestId, projectId, taskId, builder = false }) {
  const apis = useApis(auth.request)
  if (!valid(requestId, projectId, taskId)) return <Invalid />
  const user = auth.current.user
  if (builder) return <RequestBuilderPage key={requestId ?? `${projectId}:${taskId ?? ''}`} api={apis.requests} tasks={apis.tasks} projects={apis.projects}
    projectId={projectId} requestId={requestId} initialTaskId={taskId} user={user} />
  return <RequestTrackingPage key={requestId} api={apis.requests} tasks={apis.tasks} projects={apis.projects} requestId={requestId.toLowerCase()} user={user} />
}

export function SiteDeliveriesRoute({ auth, deliveryId }) {
  const apis = useApis(auth.request)
  if (!valid(deliveryId)) return <Invalid />
  return deliveryId ? <ReceivingInspectionPage key={deliveryId} deliveries={apis.deliveries} deliveryId={deliveryId.toLowerCase()} />
    : <SiteReceivingPage deliveries={apis.deliveries} />
}
