import { TaskRoute } from '../task-management/TaskPages.jsx'
import { useCallback, useMemo, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { createProjectApi } from './projectApi.js'
import { ProjectDetailPage } from './ProjectDetailPage.jsx'
import { ProjectListPage } from './ProjectListPage.jsx'
import { RfqRoute } from '../rfq-management/RfqPages.jsx'
import { canViewBuyerRfqs } from '../rfq-management/rfqApi.js'
import { ProjectMaterialRequestsRoute } from '../material-requests/MaterialRequestPages.jsx'
import { canManageProjects, canReadProjects, projectIdPattern } from './projectValidation.js'
import './project-management.css'
import { t } from '../../i18n/i18n.js'

export function ProjectWorkspace({ auth, path }) {
  const api = useMemo(() => createProjectApi(auth.request), [auth.request])
  const [created, setCreated] = useState(null)
  const consumed = useCallback(() => setCreated(null), [])
  const user = auth.current.user
  if (!canReadProjects(user)) return <section className="projects-page"><h1>{t("Project access unavailable")}</h1><p>{t("Your current role does not include a general Project directory.")}</p><a href="/" onClick={event => { event.preventDefault(); navigate('/') }}>{t("Back to account")}</a></section>
  if (path === '/projects') return <ProjectListPage api={api} manager={canManageProjects(user)} onCreated={value => { setCreated(value); navigate('/projects/' + value.project.projectId) }} />
  const tasks = path.match(/^\/projects\/([^/]+)\/tasks$/)
  if (tasks) return <TaskRoute auth={auth} projectId={tasks[1]} />
  const requests = path.match(/^\/projects\/([^/]+)\/material-requests$/)
  if (requests) return <ProjectMaterialRequestsRoute auth={auth} projectId={requests[1]} />
  const rfqs = path.match(/^\/projects\/([^/]+)\/rfqs$/)
  if (rfqs) return <RfqRoute auth={auth} projectId={rfqs[1]} />
  const projectId = path.slice('/projects/'.length)
  if (!projectIdPattern.test(projectId)) return <section className="projects-page"><h1>{t("Project unavailable")}</h1><p>{t("This Project address is invalid.")}</p><a href="/projects" onClick={event => { event.preventDefault(); navigate('/projects') }}>{t("Back to Projects")}</a></section>
  return <ProjectDetailPage key={projectId} api={api} projectId={projectId} manager={canManageProjects(user)} buyerRfqs={canViewBuyerRfqs(user)} currentUserId={user.id} initial={created?.project.projectId === projectId ? created : null} onInitialUsed={consumed} />
}
