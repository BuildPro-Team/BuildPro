import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { followLink, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectDate, ProjectFailure, ProjectLoading, ProjectNameForm, ProjectNotice } from './ProjectControls.jsx'
import { ProjectMembers } from './ProjectMembers.jsx'
import { useProjectRead, useProjectWrite } from './useProjectRequests.js'
import { roleLabel } from './projectValidation.js'
import { createTaskApi, taskStatuses } from '../task-management/taskApi.js'
import { createMaterialRequestApi } from '../material-requests/materialRequestApi.js'
import { statusLabel as requestStatusLabel } from '../material-requests/materialRequestValidation.js'
import { createRfqApi } from '../rfq-management/rfqApi.js'
import { Symbol } from '../../components/Symbol.jsx'
import { TopbarActions } from '../../layouts/PageChrome.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'
import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'

// 04 · Project Details Workspace. Previews read the existing Project-scoped list APIs (first page only);
// each failure stays inside its own card and never replaces the Project's state or error handling.
export function ProjectDetailPage({ api, request, projectId, manager, buyerRfqs, currentUserId, initial, onInitialUsed }) {
  useEffect(() => { if (initial) onInitialUsed() }, [initial, onInitialUsed])
  const [editing, setEditing] = useState(false); const [draft, setDraft] = useState(''); const [confirmation, setConfirmation] = useState(null)
  const [message, setMessage] = useState(null); const write = useProjectWrite()
  const [membersVersion, setMembersVersion] = useState(0)
  const renameButton = useRef(null); const title = useRef(null)
  const onError = useCallback(error => { if ([403, 404].includes(error.status)) { setConfirmation(null); setEditing(false); setDraft(''); setMessage(null) } }, [])
  const load = useCallback(signal => api.detail(projectId, signal), [api, projectId]); const read = useProjectRead(load, initial, onError)
  const denied = read.fail
  const ready = read.status === 'ready'
  usePageTrail([{ label: t("Projects"), href: '/projects', ariaLabel: t("Back to Projects") }, { label: ready ? read.data.project.name : t("Project details") }])
  async function rename(name) {
    const result = await write.run(signal => api.rename(projectId, name, read.data.etag, signal))
    if (result.ok) { read.replace(result.value); setEditing(false); setMessage('Project name saved.') }
    else if (result.error) reconcile(result.error)
  }
  function reconcile(error) {
    setConfirmation(null)
    if ([403, 404].includes(error.status)) denied(error)
    else if ([409, 412, 428].includes(error.status)) { read.reload(); setMessage('Latest details are being loaded. Your unsaved name is kept; review it before submitting again.') }
  }
  async function complete() {
    const result = await write.run(signal => api.complete(projectId, confirmation.etag, signal))
    if (result.ok) { read.replace(result.value); setConfirmation(null); setEditing(false); setMessage('Project completed. Membership administration remains available.'); requestAnimationFrame(() => title.current?.focus()) }
    else if (result.error) reconcile(result.error)
  }
  const previews = useProjectPreviews(request, projectId, ready, buyerRfqs)
  const team = useTeamPreview(api, projectId, ready && manager, membersVersion)
  const project = read.data?.project
  const count = value => value === undefined ? '—' : formatNumber(value)
  return <section className="projects-page project-workspace">
    <TopbarActions>
      <a className="bp-topbar-action" href={newConversationPath('PROJECT', projectId)} onClick={followLink}><Symbol name="chat" size={18} /><span>{t("Project Messages")}</span></a>
    </TopbarActions>
    {read.status === 'loading' && <ProjectLoading label={t("Project details")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {message && <ProjectNotice>{t(message)}</ProjectNotice>}
    {!editing && ready && <ProjectNotice error={write.error} />}
    {write.error && ready && <button className="auth-secondary" onClick={read.reload}>{t("Reload latest details")}</button>}
    {ready && <>
      <section className="pw-hero" aria-labelledby="project-title">
        <svg className="pw-hero__pattern" viewBox="0 0 400 260" fill="none" aria-hidden="true" focusable="false"><path d="M60 260V60L200 20L340 60V260" stroke="#E6AE55" strokeWidth="1.2" /><line x1="200" y1="20" x2="200" y2="260" stroke="#DBF7F0" strokeWidth="0.8" /></svg>
        <div className="pw-hero__top">
          <div className="pw-hero__heading">
            <div className="pw-hero__meta">
              <span className={`pw-hero__status pw-hero__status--${project.status.toLowerCase()}`}>{project.status === 'ACTIVE' ? t('Active') : t('Completed')}</span>
              <span className="pw-hero__mono">{t("Created")} <ProjectDate value={project.createdAt} /></span>
            </div>
            <h1 ref={title} tabIndex={-1} id="project-title">{project.name}</h1>
          </div>
          {manager && project.status === 'ACTIVE' && <div className="pw-hero__actions">
            <button ref={renameButton} className="pw-hero__button" disabled={write.pending || editing} onClick={() => { write.clear(); setDraft(project.name); setEditing(true); setMessage(null) }}><Symbol name="edit" size={18} /><span>{t("Rename Project")}</span></button>
            <button className="pw-hero__button pw-hero__button--accent" disabled={write.pending || editing} onClick={() => { write.clear(); setConfirmation({ etag: read.data.etag, name: project.name }) }}><Symbol name="taskAlt" size={18} /><span>{t("Complete Project")}</span></button>
          </div>}
        </div>
        <dl className="pw-hero__summary">
          <div><dt>{t("Project Tasks")}</dt><dd>{count(previews.tasks.data?.page.totalItems)}</dd></div>
          <div><dt>{t("Material Requests")}</dt><dd>{count(previews.requests.data?.page.totalItems)}</dd></div>
          {buyerRfqs && <div><dt>{t("Project RFQs")}</dt><dd>{count(previews.rfqs.data?.page.totalItems)}</dd></div>}
        </dl>
      </section>
      <RecordImage kind="projects" id={projectId} className="bp-record-photo" alt={t('Project image')} edit={!editing && !write.pending} onChanged={read.reload} />
      <nav className="pw-tabs" aria-label={t("Project workspace areas")}>
        <a href={`/projects/${projectId}`} aria-current="page" onClick={followLink}>{t("Overview")}</a>
        <a href={`/projects/${projectId}/tasks`} onClick={followLink}>{t('Tasks ({count})', { count: count(previews.tasks.data?.page.totalItems) })}</a>
        <a href={`/projects/${projectId}/material-requests`} onClick={followLink}>{t('Material Requests ({count})', { count: count(previews.requests.data?.page.totalItems) })}</a>
        {buyerRfqs && <a href={`/projects/${projectId}/rfqs`} onClick={followLink}>{t('RFQs ({count})', { count: count(previews.rfqs.data?.page.totalItems) })}</a>}
        {manager && <a href={`/projects/${projectId}/approvals`} onClick={followLink}>{t("Approval Center")}</a>}
        {manager && <a href={`/projects/${projectId}/team`} onClick={followLink}>{t('Team ({count})', { count: count(team.data?.page.totalItems) })}</a>}
      </nav>
      {project.status === 'COMPLETED' && <p className="project-readonly">{t("This Project is completed. Its business details are read-only.")}</p>}
      {editing && manager && project.status === 'ACTIVE' && <section className="project-panel"><h2>{t("Rename Project")}</h2><ProjectNameForm label={t("New Project name")} value={draft} onChange={setDraft} onSubmit={rename} onCancel={() => { setEditing(false); write.clear(); requestAnimationFrame(() => renameButton.current?.focus()) }} pending={write.pending} error={write.error} submitLabel={t("Save name")} /></section>}
      <div className="pw-overview">
        <div className="pw-overview__main">
          <RequestsPreview read={previews.requests} projectId={projectId} manager={manager} />
          {buyerRfqs && <RfqPreview read={previews.rfqs} projectId={projectId} />}
        </div>
        <div className="pw-overview__side">
          <TeamCard manager={manager} team={team} projectId={projectId} />
          <TasksPreview read={previews.tasks} projectId={projectId} />
        </div>
      </div>
      {manager ? <div id="pw-team"><ProjectMembers api={api} projectId={projectId} currentUserId={currentUserId} onDenied={denied} onChanged={() => setMembersVersion(value => value + 1)} /></div> : null}
    </>}
    {confirmation && <ProjectConfirm title={t("Complete Project?")} confirmLabel={t("Confirm completion")} pending={write.pending} onConfirm={complete} onCancel={() => setConfirmation(null)}><p>{t('Complete {name}? Its name and business details will become read-only. This action cannot be reversed.', { name: confirmation.name })}</p><p>{t("You can still manage Project membership.")}</p></ProjectConfirm>}
  </section>
}

// First-page previews for the Project's Tasks, Material Requests and RFQs through their existing APIs.
function useProjectPreviews(request, projectId, ready, buyerRfqs) {
  const apis = useMemo(() => ({ tasks: createTaskApi(request), requests: createMaterialRequestApi(request), rfqs: createRfqApi(request) }), [request])
  const tasks = usePreview(useCallback(signal => apis.tasks.list(projectId, { page: 1, pageSize: 3 }, signal), [apis, projectId]), ready)
  const requests = usePreview(useCallback(signal => apis.requests.list(projectId, { page: 1, pageSize: 3 }, signal), [apis, projectId]), ready)
  const rfqs = usePreview(useCallback(signal => apis.rfqs.buyerList(projectId, 1, signal), [apis, projectId]), ready && buyerRfqs)
  return { tasks, requests, rfqs }
}

function useTeamPreview(api, projectId, enabled, version) {
  return usePreview(useCallback(signal => api.members(projectId, { page: 1, pageSize: 4 }, signal), [api, projectId]), enabled, version)
}

// Results are tagged with the loader and version that produced them, so a stale response never shows as current.
function usePreview(load, enabled, version = 0) {
  const [state, setState] = useState({ owner: null, version: -1, status: 'idle', data: null })
  useEffect(() => {
    if (!enabled) return undefined
    const controller = new AbortController()
    load(controller.signal).then(data => { if (!controller.signal.aborted) setState({ owner: load, version, status: 'ready', data }) },
      error => { if (!controller.signal.aborted && error.name !== 'AbortError') setState({ owner: load, version, status: 'error', data: null }) })
    return () => controller.abort()
  }, [load, enabled, version])
  if (!enabled) return { status: 'idle', data: null }
  if (state.owner !== load) return { status: 'loading', data: null }
  // A refresh after a membership change keeps the previous roster visible until the new page arrives.
  return state.version === version ? state : { ...state, status: 'loading' }
}

function PreviewCard({ id, title, subtitle, link, children }) {
  return <section className="pw-card" aria-labelledby={id}>
    <header className="pw-card__header">
      <div><h2 id={id}>{title}</h2>{subtitle && <p>{subtitle}</p>}</div>
      {link}
    </header>
    {children}
  </section>
}

function PreviewState({ read, empty, unavailable }) {
  if (read.status === 'loading' && !read.data) return <p className="pw-card__empty" aria-busy="true">{t("Loading…")}</p>
  if (read.status === 'error') return <p className="pw-card__empty">{unavailable}</p>
  if (read.data && !read.data.data.length) return <p className="pw-card__empty">{empty}</p>
  return null
}

const dayFormat = localDateFormat({ dateStyle: 'medium', timeZone: 'UTC' })
const day = value => dayFormat.format(new Date(value + 'T00:00:00Z'))
const requestTone = { PENDING_APPROVAL: 'warning', APPROVED: 'success', MODIFICATION_REQUESTED: 'error', REJECTED: 'error', DRAFT: 'neutral' }

function RequestsPreview({ read, projectId, manager }) {
  return <PreviewCard id="project-requests-preview" title={t("Material Requests")} subtitle={t("Latest requests in this Project")}
    link={<a className="pw-card__link" href={`/projects/${projectId}/material-requests`} onClick={followLink}><span>{t("Manage Requests")}</span><Symbol name="arrowForward" size={16} /></a>}>
    <PreviewState read={read} empty={t("No Material Requests yet.")} unavailable={t("Material Requests are unavailable here. Open Manage Requests to try again.")} />
    {read.data?.data.length > 0 && <ul className="pw-rows">{read.data.data.map(row => {
      const review = manager && row.status === 'PENDING_APPROVAL'
      return <li key={row.materialRequestId}>
        <div className="pw-row__text">
          <span className={`pw-pill pw-pill--${requestTone[row.status] ?? 'neutral'}`}>{t(requestStatusLabel(row.status))}</span>
          <span className="pw-row__detail">{t('Requested by {name}', { name: row.requestedByName })} · {t(row.itemCount === 1 ? '{count} item' : '{count} items', { count: formatNumber(row.itemCount) })}{row.requiredDate && <> · {t("Required")} <time dateTime={row.requiredDate}>{day(row.requiredDate)}</time></>}</span>
        </div>
        <a className={`pw-row__action${review ? ' pw-row__action--primary' : ''}`} href={`/material-requests/${row.materialRequestId}`} onClick={followLink}
          aria-label={t('Open Material Request from {name}', { name: row.requestedByName })}>{review ? t("Review") : t("View Detail")}</a>
      </li>
    })}</ul>}
  </PreviewCard>
}

const rfqLabels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled' }
const rfqTone = { ISSUED: 'success', DRAFT: 'neutral', CANCELLED: 'error' }
const deadlineFormat = localDateFormat({ dateStyle: 'medium' })
function RfqPreview({ read, projectId }) {
  return <PreviewCard id="project-rfqs-preview" title={t("Project RFQs")} subtitle={t("Active and draft requests for quotation")}
    link={<a className="pw-card__link" href={`/projects/${projectId}/rfqs`} onClick={followLink}><span>{t("Manage RFQs")}</span><Symbol name="arrowForward" size={16} /></a>}>
    <PreviewState read={read} empty={t("No RFQs yet.")} unavailable={t("RFQs are unavailable here. Open Manage RFQs to try again.")} />
    {read.data?.data.length > 0 && <ul className="pw-rows">{read.data.data.slice(0, 3).map(rfq => <li key={rfq.rfqId}>
      <div className="pw-row__text">
        <span className="pw-row__line"><span className={`pw-pill pw-pill--${rfqTone[rfq.status]}`}>{t(rfqLabels[rfq.status])}</span><span className="pw-mono">{rfq.currencyCode}</span></span>
        <h3><bdi>{rfq.title}</bdi></h3>
        <span className="pw-mono">{t("Submission Deadline")}: <time dateTime={rfq.submissionDeadline}>{deadlineFormat.format(new Date(rfq.submissionDeadline))}</time></span>
      </div>
      <a className="pw-row__action" href={`/rfqs/${rfq.rfqId.toLowerCase()}`} onClick={followLink} aria-label={t('Open RFQ {title}', { title: rfq.title })}>{t("Open RFQ")}</a>
    </li>)}</ul>}
  </PreviewCard>
}

const taskTone = { NOT_STARTED: 'neutral', IN_PROGRESS: 'warning', COMPLETED: 'success' }
function TasksPreview({ read, projectId }) {
  return <PreviewCard id="project-tasks-preview" title={t("Recent Tasks")}
    link={<a className="pw-card__link" href={`/projects/${projectId}/tasks`} onClick={followLink}><span>{t("All Tasks")}</span><Symbol name="arrowForward" size={16} /></a>}>
    <PreviewState read={read} empty={t("No Tasks yet.")} unavailable={t("Tasks are unavailable here. Open All Tasks to try again.")} />
    {read.data?.data.length > 0 && <ul className="pw-task-cards">{read.data.data.map(task => <li key={task.taskId}>
      <a href={`/tasks/${task.taskId}`} onClick={followLink}>
        <span className={`pw-pill pw-pill--${taskTone[task.status]}`}>{t(taskStatuses[task.status])}</span>
        <bdi className="pw-task-cards__title">{task.title}</bdi>
        <span className="pw-row__detail">{task.assigneeName ? t('Assigned: {name}', { name: task.assigneeName }) : t("Unassigned")}{task.dueDate && <> · {t("Due")} <time dateTime={task.dueDate}>{day(task.dueDate)}</time></>}</span>
      </a>
    </li>)}</ul>}
  </PreviewCard>
}

const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || '·'
function TeamCard({ manager, team, projectId }) {
  return <PreviewCard id="pw-team-preview" title={t("Project Team")}
    link={manager ? <a className="pw-card__link" href={`/projects/${projectId}/team`} onClick={followLink}><span>{t("Team Directory")}</span></a> : null}>
    {manager ? <>
      <PreviewState read={team} empty={t("No members yet.")} unavailable={t("Members are unavailable here. Use Manage Members to try again.")} />
      {team.data?.data.length > 0 && <ul className="pw-team" aria-label={t("Project team")}>{team.data.data.map((member, index) => <li key={member.userId}>
        <span className={`pw-team__avatar pw-team__avatar--${index === 0 ? 'primary' : member.buyerRoles.includes('PROCUREMENT_OFFICER') ? 'accent' : 'soft'}`} aria-hidden="true">{initials(member.fullName)}</span>
        <span className="pw-team__person"><bdi className="pw-team__name">{member.fullName}</bdi>
          <span className="pw-mono">{member.buyerRoles.map(role => t(roleLabel(role))).join(' · ')} · {t("Joined")} <ProjectDate value={member.joinedAt} /></span></span>
      </li>)}</ul>}
    </> : <p className="project-readonly">{t("You have read-only access to this Project.")}</p>}
  </PreviewCard>
}
