import { useCallback, useId, useMemo, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { createMaterialRequestApi } from '../material-requests/materialRequestApi.js'
import { displayRequiredDate, quantityError, requiredDateError } from '../material-requests/materialRequestValidation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { createProjectApi } from '../project-management/projectApi.js'
import { canReadProjects, projectIdPattern, projectNameError, trimProjectText } from '../project-management/projectValidation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { createTaskApi, taskStatuses } from './taskApi.js'
import { t } from '../../i18n/i18n.js'
import { EmptyState } from '../../components/EmptyState.jsx'
import { StatusBadge } from '../../components/StatusBadge.jsx'

const TaskLink = ({ href, children }) => <a className="project-text-link" href={href} onClick={followLink}>{children}</a>
const isDenied = error => [401, 403, 404].includes(error?.status)

function ReadState({ read, label }) {
  if (read.status === 'loading') return <ProjectLoading label={t(label)} />
  if (read.error) return <ProjectFailure error={read.error} onRetry={read.reload} />
  return null
}

export function TaskRoute({ auth, taskId, projectId }) {
  const request = auth.request
  const api = useMemo(() => createTaskApi(request), [request])
  const projects = useMemo(() => createProjectApi(request), [request])
  const catalog = useMemo(() => createMaterialRequestApi(request), [request])
  if (!canReadProjects(auth.current.user) || !projectIdPattern.test(taskId ?? projectId ?? ''))
    return <section className="projects-page"><h1>{t("Task access unavailable")}</h1><TaskLink href="/projects">{t("Back to Projects")}</TaskLink></section>
  return taskId ? <TaskDetail key={taskId} id={taskId} api={api} projects={projects} catalog={catalog} />
    : <TaskList key={projectId} id={projectId} api={api} projects={projects} />
}

function TaskList({ id, api, projects }) {
  const [status, setStatus] = useState(''); const [number, setNumber] = useState(1); const [creating, setCreating] = useState(false)
  const load = useCallback(signal => api.list(id, { status, page: number }, signal), [api, id, status, number])
  const read = useProjectRead(load)
  return <section className="projects-page">
    <TaskLink href={'/projects/' + id}>{t("← Back to Project")}</TaskLink>
    <header className="project-page-header"><div><h1>{t("Tasks")}</h1></div>
      {read.data?.canCreate && <button type="button" className="auth-primary" onClick={() => setCreating(value => !value)}>{creating ? t('Close form') : t('New Task')}</button>}
    </header>
    {creating && read.data?.canCreate && <TaskForm projectId={id} projects={projects}
      onSave={(body, signal) => api.create(id, body, signal)} onSaved={({ task }) => navigate('/tasks/' + task.taskId)}
      onCancel={() => setCreating(false)} onDenied={read.fail} />}
    <div className="project-field"><label htmlFor="task-filter">{t("Status")}</label>
      <select id="task-filter" value={status} onChange={event => { setStatus(event.target.value); setNumber(1) }}>
        <option value="">{t("All statuses")}</option>
        {Object.entries(taskStatuses).map(([code, title]) => <option key={code} value={code}>{t(title)}</option>)}
      </select>
    </div>
    <ReadState read={read} label={t("Tasks")} />
    {read.data && <>
      {read.data.data.length ? <ul className="project-grid" aria-label={t("Tasks")}>{read.data.data.map(task => <li className="project-card" key={task.taskId}>
        <h2><TaskLink href={'/tasks/' + task.taskId}><bdi>{task.title}</bdi></TaskLink></h2>
        <TaskSummary task={task} />
      </li>)}</ul> : <EmptyState role="status" title={t("No Tasks found.")} />}
      <ProjectPagination page={read.data.page} label={t("Tasks")} onPage={setNumber} />
    </>}
  </section>
}

function TaskSummary({ task }) {
  const [today] = useState(() => new Date().toISOString().slice(0, 10))
  const overdue = task.status !== 'COMPLETED' && task.dueDate && task.dueDate < today
  return <>
    <p className="bp-status-line"><StatusBadge status={task.status}>{t(taskStatuses[task.status])}</StatusBadge><span>{task.assigneeName ?? t('Unassigned')}</span></p>
    <p>{t("Due")}{' '}{displayRequiredDate(task.dueDate ?? null)}{overdue ? t(' · Overdue') : ''}</p>
  </>
}

function TaskForm({ projectId, initial, projects, onSave, onSaved, onCancel, onDenied, onStale, refreshing }) {
  const [title, setTitle] = useState(initial?.title ?? '')
  const [dueDate, setDueDate] = useState(initial?.dueDate ?? '')
  const [assignee, setAssignee] = useState(initial?.assignedToUserId ?? '')
  const [search, setSearch] = useState('')
  const [validation, setValidation] = useState(null)
  const formId = useId(); const write = useProjectWrite()
  const load = useCallback(signal => projects.members(projectId, { search: search.trim(), pageSize: 100 }, signal), [projects, projectId, search])
  const members = useProjectRead(load)
  const choices = (members.data?.data ?? []).filter(person => person.buyerRoles.includes('SITE_ENGINEER'))
  async function save(event) {
    event.preventDefault()
    const error = projectNameError(title) || requiredDateError(dueDate)
    setValidation(error)
    if (error) return
    const body = { title: trimProjectText(title), dueDate: dueDate || null }
    if (!initial || (initial.assignedToUserId ?? '') !== assignee) body.assignedToUserId = assignee || null
    const result = await write.run(signal => onSave(body, signal))
    if (result.ok) onSaved(result.value)
    else if (isDenied(result.error)) onDenied(result.error)
    else if (result.error?.status === 412) onStale?.()
  }
  return <form className="project-panel project-name-form" onSubmit={save} aria-busy={write.pending}>
    <h2>{initial ? t('Edit Task') : t('New Task')}</h2>
    <div className="project-field"><label htmlFor={formId + '-title'}>{t("Title")}</label>
      <input id={formId + '-title'} value={title} onChange={event => setTitle(event.target.value)} required /></div>
    <div className="project-field"><label htmlFor={formId + '-due'}>{t("Due date")}</label>
      <input id={formId + '-due'} type="date" value={dueDate} onChange={event => setDueDate(event.target.value)} /></div>
    <div className="project-field"><label htmlFor={formId + '-search'}>{t("Find a Site Engineer")}</label>
      <input id={formId + '-search'} type="search" value={search} onChange={event => setSearch(event.target.value)} /></div>
    <div className="project-field"><label htmlFor={formId + '-assignee'}>{t("Assignee")}</label>
      <select id={formId + '-assignee'} value={assignee} onChange={event => setAssignee(event.target.value)}>
        <option value="" disabled={initial?.status === 'IN_PROGRESS'}>{t("Unassigned")}</option>
        {assignee && !choices.some(person => person.userId === assignee) && <option value={assignee}>{initial?.assignedToUserId === assignee ? initial.assigneeName : t('Selected Site Engineer')}</option>}
        {choices.map(person => <option key={person.userId} value={person.userId}>{person.fullName}</option>)}
      </select>
    </div>
    <ReadState read={members} label={t("Project members")} />
    {validation && <ProjectNotice error={new Error(validation)} />}
    <ProjectNotice error={write.error} />
    {write.error?.fields?.includes('assignedToUserId') && <p>{t("Select an active Site Engineer who is a member of this Project.")}</p>}
    <div className="project-actions"><button className="auth-primary" disabled={write.pending || refreshing} type="submit">{initial ? t('Save Task') : t('Create Task')}</button>
      <button className="auth-secondary" type="button" disabled={write.pending} onClick={onCancel}>{t("Cancel")}</button></div>
  </form>
}

function TaskDetail({ id, api, projects, catalog }) {
  const [editing, setEditing] = useState(false); const [confirming, setConfirming] = useState(false)
  const [needsRefresh, setNeedsRefresh] = useState(false)
  const load = useCallback(signal => api.detail(id, signal), [api, id])
  const read = useProjectRead(load); const write = useProjectWrite(); const refreshRead = useProjectWrite()
  async function refresh() {
    setNeedsRefresh(true)
    const latest = await refreshRead.run(signal => api.detail(id, signal))
    if (latest.ok) read.replace(latest.value)
    else if (isDenied(latest.error)) read.fail(latest.error)
  }
  const task = read.data?.task
  async function advance() {
    const result = await write.run(signal => api.advance(id, task.status === 'IN_PROGRESS', read.data.etag, signal))
    setConfirming(false)
    if (result.ok) read.replace(result.value)
    else if (isDenied(result.error)) read.fail(result.error)
    else if (result.error?.status === 412) refresh()
  }
  return <section className="projects-page">
    <TaskLink href={task ? '/projects/' + task.projectId + '/tasks' : '/projects'}>{t("← Back to Tasks")}</TaskLink>
    <ReadState read={read} label={t("Task")} />
    {task && <>
      <header className="project-page-header"><div><h1><bdi>{task.title}</bdi></h1><TaskSummary task={task} /></div>
        <div className="project-actions">
          {task.canManage && <button className="auth-secondary" type="button" onClick={() => setEditing(value => !value)}>{t("Edit Task")}</button>}
          {task.canOperate && task.assignedToUserId && <button className="auth-primary" type="button" onClick={() => { write.clear(); setConfirming(true) }}>
            {task.status === 'NOT_STARTED' ? t('Start Task') : t('Complete Task')}
          </button>}
        </div>
      </header>
      {needsRefresh && <ProjectNotice>{t("Review the refreshed Task before retrying.")}</ProjectNotice>}
      <ProjectNotice error={write.error} />
      {editing && task.canManage && <TaskForm projectId={task.projectId} initial={task} projects={projects}
        onSave={(body, signal) => api.edit(id, body, read.data.etag, signal)}
        onSaved={value => { read.replace(value); setEditing(false); setNeedsRefresh(false) }}
        onCancel={() => setEditing(false)} onDenied={read.fail} onStale={refresh} refreshing={refreshRead.pending} />}
      {confirming && <ProjectConfirm title={task.status === 'IN_PROGRESS' ? t('Complete Task') : t('Start Task')}
        confirmLabel={task.status === 'IN_PROGRESS' ? t('Complete') : t('Start')} pending={write.pending} onConfirm={advance} onCancel={() => setConfirming(false)}>
        <p>{task.status === 'IN_PROGRESS' ? t('Completion freezes the Task and its requirements.') : t('Start work on this Task.')}</p>
      </ProjectConfirm>}
      <TaskRequirements task={task} api={api} catalog={catalog} onDenied={read.fail} />
    </>}
  </section>
}

function TaskRequirements({ task, api, catalog, onDenied }) {
  const [number, setNumber] = useState(1); const [adding, setAdding] = useState(false); const [editing, setEditing] = useState(null)
  const [search, setSearch] = useState(''); const [material, setMaterial] = useState('')
  const [quantity, setQuantity] = useState(''); const [fieldError, setFieldError] = useState(null)
  const load = useCallback(signal => api.requirements(task.taskId, number, signal), [api, task.taskId, number])
  const loadCatalog = useCallback(signal => adding ? catalog.materials(search.trim(), signal) : Promise.resolve([]), [adding, catalog, search])
  const read = useProjectRead(load); const catalogRead = useProjectRead(loadCatalog); const write = useProjectWrite()
  const formId = useId()
  async function save(event) {
    event.preventDefault()
    if (editing && !latest) return
    const error = quantityError(quantity) || (adding && !material ? 'Select a Material.' : null)
    setFieldError(error); if (error) return
    const result = await write.run(signal => adding ? api.addRequirement(task.taskId, { materialId: material, requiredQuantity: quantity }, signal)
      : api.editRequirement(latest.taskMaterialRequirementId, quantity, latest.etag, signal))
    if (result.ok) { setEditing(null); setAdding(false); read.reload() }
    else if (isDenied(result.error)) onDenied(result.error)
    else if (result.error?.status === 412) read.reload()
  }
  const latest = editing && read.data?.data.find(row => row.taskMaterialRequirementId === editing.taskMaterialRequirementId)
  const open = line => { write.clear(); setFieldError(null); setEditing(line); setAdding(!line); setQuantity(line?.requiredQuantity ?? ''); setMaterial('') }
  return <section className="project-panel">
    <div className="project-section-header"><h2>{t("Material requirements")}</h2>
      {task.canOperate && <button className="auth-secondary" type="button" onClick={() => open(null)} disabled={write.pending}>{t("Add requirement")}</button>}
    </div>
    <ReadState read={read} label={t("Material requirements")} />
    {read.data && <>
      {read.data.data.length ? <ul className="project-member-list" aria-label={t("Material requirements")}>{read.data.data.map(line =>
        <li className="mr-item" key={line.taskMaterialRequirementId}><strong>{line.materialName}</strong><p>{line.requiredQuantity} {line.unit}</p>
          {task.canOperate && <button className="auth-secondary" type="button" disabled={write.pending} onClick={() => open(line)}>{t("Change quantity")}</button>}</li>)}</ul>
        : <ProjectNotice>{t("No Material requirements yet.")}</ProjectNotice>}
      <ProjectPagination page={read.data.page} label={t("Requirements")} onPage={setNumber} />
    </>}
    {task.canOperate && (adding || editing) && <form className="project-name-form" onSubmit={save} aria-busy={write.pending}>
      {adding ? <>
        <div className="project-field"><label htmlFor={formId + '-search'}>{t("Find a Catalog Material")}</label>
          <input id={formId + '-search'} type="search" value={search} onChange={event => setSearch(event.target.value)} /></div>
        <div className="project-field"><label htmlFor={formId + '-material'}>{t("Material")}</label>
          <select id={formId + '-material'} value={material} onChange={event => setMaterial(event.target.value)} required>
            <option value="">{t("Choose a Material")}</option>
            {material && !catalogRead.data?.some(row => row.materialId === material) && <option value={material}>{t("Selected Material")}</option>}
            {(catalogRead.data ?? []).map(row => <option key={row.materialId} value={row.materialId}>{row.name} ({row.defaultUnit})</option>)}
          </select>
        </div>
        <ReadState read={catalogRead} label={t("Catalog")} />
        <p className="project-hint">{t("The chosen Material and its Catalog unit become fixed when saved.")}</p>
      </> : <h3>{editing.materialName} ({editing.unit})</h3>}
      <div className="project-field"><label htmlFor={formId + '-qty'}>{t("Required quantity")}</label>
        <input id={formId + '-qty'} inputMode="decimal" value={quantity} onChange={event => setQuantity(event.target.value)} required /></div>
      {fieldError && <ProjectNotice error={new Error(fieldError)} />}
      <div className="project-actions"><button className="auth-primary" disabled={write.pending || Boolean(editing && !latest)} type="submit">{t("Save requirement")}</button>
        <button className="auth-secondary" disabled={write.pending} type="button" onClick={() => { setAdding(false); setEditing(null); write.clear() }}>{t("Cancel")}</button></div>
    </form>}
    <ProjectNotice error={write.error} />
  </section>
}

export function TaskSelect({ api, projectId, value, onChange, disabled }) {
  const id = useId(); const [page, setPage] = useState(1)
  const load = useCallback(signal => api.list(projectId, { page }, signal), [api, projectId, page])
  const read = useProjectRead(load)
  const rows = read.data?.data ?? []
  return <div className="project-field">
    <label htmlFor={id}>{t("Task (optional)")}</label>
    <select id={id} value={value} onChange={event => onChange(event.target.value)} disabled={disabled || read.status !== 'ready'}>
      <option value="">{t("No linked Task")}</option>
      {value && !rows.some(task => task.taskId === value) && <option value={value}>{t("Selected Task")}</option>}
      {rows.map(task => <option key={task.taskId} value={task.taskId} dir="auto">{task.title}</option>)}
    </select>
    <ReadState read={read} label={t("Tasks")} />
    <ProjectPagination page={read.data?.page} label={t("Task options")} onPage={setPage} />
  </div>
}
