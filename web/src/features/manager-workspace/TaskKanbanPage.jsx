import { useCallback, useId, useMemo, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { projectNameError, trimProjectText } from '../project-management/projectValidation.js'
import { quantityError, requiredDateError } from '../material-requests/materialRequestValidation.js'
import { taskStatuses } from '../task-management/taskApi.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Dialog, Drawer, Empty, Failure, Loading, Masthead, Notice, Pill, Segmented, ShortId, Vignette } from './ManagerKit.jsx'
import { filterTasks, groupTasks, isOverdue, localToday, taskColumns } from './managerPresentation.js'

const columnMeta = { NOT_STARTED: ['01', 'neutral'], IN_PROGRESS: ['02', 'accent'], COMPLETED: ['03', 'success'] }
const stale = error => [409, 412, 428].includes(error?.status)
const denied = error => [401, 403, 404].includes(error?.status)
const maxPages = 10

/** ARCH-02 · Site Execution & Task Kanban. Actions follow the server's canCreate/canManage/canOperate flags. */
export function TaskKanbanPage({ api, projects, catalog, projectId }) {
  const [view, setView] = useState('BOARD'); const [engineer, setEngineer] = useState('ALL')
  const [inspecting, setInspecting] = useState(null); const [creating, setCreating] = useState(false)
  const [transition, setTransition] = useState(null); const [version, setVersion] = useState(0); const [message, setMessage] = useState(null)
  const [today] = useState(localToday)
  const projectRead = useProjectRead(useCallback(signal => projects.detail(projectId, signal), [projects, projectId]))
  const loadTasks = useCallback(async signal => {
    const rows = []; let page = 1; let result
    do { result = await api.list(projectId, { page, pageSize: 100 }, signal); rows.push(...result.data); page += 1 }
    while (page <= result.page.totalPages && page <= maxPages)
    return { tasks: rows, canCreate: result.canCreate, truncated: result.page.totalPages > maxPages }
  }, [api, projectId])
  const tasksRead = useProjectRead(loadTasks, null, undefined, version)
  const membersRead = useProjectRead(useCallback(signal => projects.members(projectId, { pageSize: 100 }, signal), [projects, projectId]))
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Task Management') }])

  const engineers = useMemo(() => (membersRead.data?.data ?? []).filter(person => person.buyerRoles.includes('SITE_ENGINEER')), [membersRead.data])
  const tasks = useMemo(() => tasksRead.data?.tasks ?? [], [tasksRead.data])
  const visible = useMemo(() => filterTasks(tasks, engineer), [tasks, engineer])
  const columns = useMemo(() => groupTasks(visible), [visible])
  const unassigned = tasks.filter(task => !task.assignedToUserId).length
  const refresh = text => { setMessage(text); setVersion(value => value + 1) }
  const canCreate = Boolean(tasksRead.data?.canCreate) && project?.status === 'ACTIVE'

  return <div className="aw-page">
    <TopbarActions>
      {canCreate && <button type="button" className="aw-btn aw-btn--primary aw-btn--topbar" onClick={() => setCreating(true)}><Symbol name="add" size={18} /><span>{t('Create Task')}</span></button>}
    </TopbarActions>
    <Masthead titleId="tasks-title" eyebrow={<>{t('Field Execution Schedule')} · <ShortId value={projectId} /></>}
      badge={project?.status === 'COMPLETED' ? <Pill tone="neutral">{t('Completed Project · read-only')}</Pill> : null}
      title={t('Site Execution & Task Kanban')}
      lede={t('Forward-only lifecycle (Not Started → In Progress → Completed). Site Engineer assignment is required before starting a task.')}
      aside={<Vignette image="metroHub" tag={project?.name} title={t('Select any task to open the Inspector')}>
        <p className="aw-vignette__caption">{t('Edit task details, assign engineers, and manage material requirement quantities.')}</p>
      </Vignette>}>
      <Chips label={t('Filter by Site Engineer')} value={engineer} onChange={setEngineer} options={[
        { value: 'ALL', label: t('All'), count: tasks.length },
        ...engineers.map(person => ({ value: person.userId, label: person.fullName })),
        { value: 'UNASSIGNED', label: t('Unassigned'), count: unassigned, tone: 'warning' },
      ]} />
      <Segmented label={t('Task view')} value={view} onChange={setView} options={[{ value: 'BOARD', label: t('Board'), icon: 'gridView' }, { value: 'LIST', label: t('List'), icon: 'viewList' }]} />
    </Masthead>
    {message && <Notice tone="success">{message}</Notice>}
    {tasksRead.data?.truncated && <Notice tone="warning">{t('Only the first 1,000 Tasks are shown on this board.')}</Notice>}
    {tasksRead.status === 'loading' && <Loading label={t('tasks')} />}
    {tasksRead.status === 'error' && <Failure error={tasksRead.error} onRetry={tasksRead.reload} />}
    {tasksRead.status === 'ready' && !tasks.length && <Empty title={t('No Tasks yet.')} message={canCreate ? t('Create the first Task for this Project.') : t('Tasks will appear here when they are created.')} icon="assignment" />}
    {tasksRead.status === 'ready' && tasks.length > 0 && (view === 'BOARD'
      ? <div className="aw-kanban">{taskColumns.map(status => <section key={status} className="aw-kanban__column" aria-labelledby={`col-${status}`}>
        <header className="aw-kanban__head"><span className="aw-kanban__num" aria-hidden="true">{columnMeta[status][0]}</span>
          <h2 id={`col-${status}`}>{t(taskStatuses[status])}</h2><span className="aw-mono aw-muted">{formatNumber(columns[status].length)}</span></header>
        {columns[status].length ? <ul className="aw-kanban__list">{columns[status].map(task => <li key={task.taskId}>
          <TaskCard task={task} today={today} tone={columnMeta[status][1]} onInspect={() => setInspecting(task.taskId)} onAdvance={() => setTransition(task)} />
        </li>)}</ul> : <p className="aw-kanban__empty">{t('No Tasks in this column.')}</p>}
      </section>)}</div>
      : <TaskTable tasks={visible} today={today} onInspect={setInspecting} onAdvance={setTransition} />)}

    {inspecting && <TaskInspector key={inspecting} api={api} catalog={catalog} taskId={inspecting} engineers={engineers}
      onClose={() => setInspecting(null)} onChanged={text => refresh(text)} onAdvance={setTransition} />}
    {creating && <CreateTaskDialog api={api} projectId={projectId} engineers={engineers} projectName={project?.name}
      onClose={() => setCreating(false)} onCreated={task => { setCreating(false); refresh(t('Task created.')); setInspecting(task.taskId) }} />}
    {transition && <TransitionDialog api={api} task={transition} onClose={() => setTransition(null)}
      onDone={task => { setTransition(null); refresh(task.status === 'COMPLETED' ? t('Task completed. It is now immutable.') : t('Task started.')) }} />}
  </div>
}

function AdvanceButton({ task, onAdvance, onInspect, compact = false }) {
  if (task.status === 'COMPLETED') return <span className="aw-done"><Symbol name="checkCircle" size={16} />{t('Done')}</span>
  if (task.status === 'NOT_STARTED' && !task.assignedToUserId)
    return task.canManage ? <button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={onInspect}>{t('Assign Engineer')}</button> : null
  if (!task.canOperate) return null
  return <button type="button" className={`aw-btn aw-btn--small ${task.status === 'IN_PROGRESS' ? 'aw-btn--success' : 'aw-btn--primary'}`} onClick={onAdvance}
    aria-label={(task.status === 'IN_PROGRESS' ? t('Complete Task {title}', { title: task.title }) : t('Start Task {title}', { title: task.title }))}>
    {task.status === 'IN_PROGRESS' ? (compact ? t('Complete') : t('Complete Task')) : t('Start Task')}</button>
}

function TaskCard({ task, today, tone, onInspect, onAdvance }) {
  const overdue = isOverdue(task, today)
  return <article className={`aw-card aw-task aw-task--${tone}`}>
    <div className="aw-task__flags"><ShortId value={task.taskId} />
      {overdue && <Pill tone="error">{t('Overdue')}</Pill>}
      {!task.assignedToUserId && task.status === 'NOT_STARTED' && <Pill tone="warning">{t('Unassigned')}</Pill>}
      {task.status === 'COMPLETED' && <Pill tone="success">{t('Immutable')}</Pill>}
    </div>
    <h3><button type="button" className="aw-task__open" onClick={onInspect}><bdi>{task.title}</bdi></button></h3>
    <div className="aw-card__foot">
      <div className="aw-person"><Avatar name={task.assigneeName ?? ''} tone={task.assigneeName ? 'soft' : 'muted'} size="sm" />
        <div><p className="aw-strong">{task.assigneeName ? <bdi>{task.assigneeName}</bdi> : t('Unassigned')}</p>
          <p className={`aw-mono ${overdue ? 'aw-text-error' : 'aw-muted'}`}><Day value={task.dueDate} fallback="No due date" /></p></div></div>
      <AdvanceButton task={task} onAdvance={onAdvance} onInspect={onInspect} compact />
    </div>
  </article>
}

function TaskTable({ tasks, today, onInspect, onAdvance }) {
  if (!tasks.length) return <Empty title={t('No Tasks match this filter.')} icon="assignment" />
  return <div className="aw-table-wrap"><table className="aw-table">
    <caption className="sr-only">{t('Tasks')}</caption>
    <thead><tr><th scope="col">{t('Task')}</th><th scope="col">{t('Status')}</th><th scope="col">{t('Site Engineer')}</th><th scope="col">{t('Due date')}</th><th scope="col" className="aw-end">{t('Action')}</th></tr></thead>
    <tbody>{tasks.map(task => <tr key={task.taskId}>
      <td><ShortId value={task.taskId} /><button type="button" className="aw-link-btn" onClick={() => onInspect(task.taskId)}><bdi>{task.title}</bdi></button></td>
      <td><Pill tone={columnMeta[task.status][1]}>{t(taskStatuses[task.status])}</Pill></td>
      <td className={task.assigneeName ? '' : 'aw-text-warning'}>{task.assigneeName ? <bdi>{task.assigneeName}</bdi> : t('Unassigned')}</td>
      <td className={`aw-mono ${isOverdue(task, today) ? 'aw-text-error' : ''}`}><Day value={task.dueDate} fallback="No date" />{isOverdue(task, today) && <span className="sr-only"> {t('Overdue')}</span>}</td>
      <td className="aw-end"><AdvanceButton task={task} onAdvance={() => onAdvance(task)} onInspect={() => onInspect(task.taskId)} /></td>
    </tr>)}</tbody>
  </table></div>
}

function EngineerOptions({ engineers, current }) {
  return <>{current && !engineers.some(person => person.userId === current.id) && <option value={current.id}>{current.name}</option>}
    {engineers.map(person => <option key={person.userId} value={person.userId}>{person.fullName}</option>)}</>
}

function CreateTaskDialog({ api, projectId, engineers, projectName, onClose, onCreated }) {
  const id = useId(); const write = useProjectWrite()
  const [title, setTitle] = useState(''); const [assignee, setAssignee] = useState(''); const [dueDate, setDueDate] = useState(''); const [error, setError] = useState(null)
  async function submit(event) {
    event.preventDefault(); if (write.pending) return
    const invalid = projectNameError(title) || requiredDateError(dueDate); setError(invalid); if (invalid) return
    const result = await write.run(signal => api.create(projectId, { title: trimProjectText(title), dueDate: dueDate || null, assignedToUserId: assignee || null }, signal))
    if (result.ok) onCreated(result.value.task)
  }
  return <Dialog title={t('Create Task')} busy={write.pending} onCancel={onClose} actions={<>
    <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={write.pending}>{t('Cancel')}</button>
    <button type="submit" form={id} className="aw-btn aw-btn--primary" disabled={write.pending}>{write.pending ? t('Creating…') : t('Create Task')}</button></>}>
    <p className="aw-kicker">{projectName}</p>
    <form id={id} className="aw-form" onSubmit={submit} noValidate>
      <div className="aw-field"><label htmlFor={id + '-title'}>{t('Task Title')}</label>
        <input id={id + '-title'} value={title} maxLength={200} required aria-invalid={Boolean(error)} onChange={event => { setTitle(event.target.value); setError(null) }} /></div>
      <div className="aw-field"><label htmlFor={id + '-eng'}>{t('Assign Site Engineer (optional)')}</label>
        <select id={id + '-eng'} value={assignee} onChange={event => setAssignee(event.target.value)}>
          <option value="">{t('Unassigned (cannot start until assigned)')}</option><EngineerOptions engineers={engineers} /></select></div>
      <div className="aw-field"><label htmlFor={id + '-due'}>{t('Due Date (optional)')}</label>
        <input id={id + '-due' } type="date" value={dueDate} onChange={event => { setDueDate(event.target.value); setError(null) }} /></div>
      {error && <p className="aw-field-error" role="alert">{t(error)}</p>}
      {write.error && <Notice tone="error">{t(write.error.message)}</Notice>}
    </form>
  </Dialog>
}

function TransitionDialog({ api, task, onClose, onDone }) {
  const write = useProjectWrite(); const complete = task.status === 'IN_PROGRESS'
  async function confirm() {
    const result = await write.run(async signal => {
      const latest = await api.detail(task.taskId, signal)
      if (latest.task.status !== task.status) throw Object.assign(new Error('The Task state changed. Review the latest details.'), { status: 409 })
      return api.advance(task.taskId, complete, latest.etag, signal)
    })
    if (result.ok) onDone(result.value.task)
  }
  return <Dialog title={complete ? t('Complete Task') : t('Start Task')} busy={write.pending} tone={complete ? 'success' : 'neutral'} onCancel={onClose} actions={<>
    <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={write.pending}>{t('Cancel')}</button>
    <button type="button" className={`aw-btn ${complete ? 'aw-btn--success' : 'aw-btn--primary'}`} onClick={confirm} disabled={write.pending}>{write.pending ? t('Saving…') : complete ? t('Complete') : t('Start')}</button></>}>
    <p><strong><bdi>{task.title}</bdi></strong></p>
    <p>{complete ? t('Completion freezes the Task and its requirements.') : t('Start work on this Task.')}</p>
    {write.error && <Notice tone="error">{t(write.error.message)}</Notice>}
  </Dialog>
}

function TaskInspector({ api, catalog, taskId, engineers, onClose, onChanged, onAdvance }) {
  const id = useId(); const write = useProjectWrite()
  const read = useProjectRead(useCallback(signal => api.detail(taskId, signal), [api, taskId]))
  const [draft, setDraft] = useState(null); const [error, setError] = useState(null); const [notice, setNotice] = useState(null)
  const task = read.data?.task
  const editable = Boolean(task?.canManage && task.status !== 'COMPLETED')
  const values = draft ?? (task ? { title: task.title, dueDate: task.dueDate ?? '', assignee: task.assignedToUserId ?? '' } : null)
  async function save(event) {
    event.preventDefault(); if (!editable || write.pending) return
    const invalid = projectNameError(values.title) || requiredDateError(values.dueDate); setError(invalid); if (invalid) return
    const body = { title: trimProjectText(values.title), dueDate: values.dueDate || null }
    if ((task.assignedToUserId ?? '') !== values.assignee) body.assignedToUserId = values.assignee || null
    const result = await write.run(signal => api.edit(taskId, body, read.data.etag, signal))
    if (result.ok) { read.replace(result.value); setDraft(null); setNotice(t('Task details saved.')); onChanged(t('Task details saved.')) }
    else if (stale(result.error)) { setNotice(t('This Task changed. The latest version is loaded; your edits are kept for review.')); refresh() }
    else if (denied(result.error)) read.fail(result.error)
  }
  async function refresh() {
    try { read.replace(await api.detail(taskId)) } catch (failure) { if (failure.name !== 'AbortError') read.fail(failure) }
  }
  const status = task?.status
  return <Drawer tone="dark" wide busy={write.pending} onClose={onClose} kicker={<>{t('Task Inspector')} · <ShortId value={taskId} /></>}
    title={task ? <bdi>{task.title}</bdi> : t('Task')}
    footer={task && <>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close')}</button>
      {status === 'NOT_STARTED' && !task.assignedToUserId && <Pill tone="warning">{t('Assign a Site Engineer to start')}</Pill>}
      {status !== 'COMPLETED' && task.assignedToUserId && task.canOperate && <button type="button" className={`aw-btn ${status === 'IN_PROGRESS' ? 'aw-btn--success' : 'aw-btn--primary'}`}
        onClick={() => { onClose(); onAdvance(task) }}>{status === 'IN_PROGRESS' ? t('Complete Task') : t('Start Task')}</button>}
      {status === 'COMPLETED' && <Pill tone="success">{t('Completed · Immutable')}</Pill>}
    </>}>
    {read.status === 'loading' && <Loading label={t('task')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {task && <>
      <ol className="aw-stepper" aria-label={t('Task lifecycle')}>{taskColumns.map(step => <li key={step} aria-current={step === status ? 'step' : undefined}
        className={step === status ? 'aw-stepper__step aw-stepper__step--current' : 'aw-stepper__step'}>{t(taskStatuses[step])}</li>)}</ol>
      {status === 'NOT_STARTED' && !task.assignedToUserId && <Notice tone="warning">{t('Assign an eligible Site Engineer before starting this task.')}</Notice>}
      {status === 'COMPLETED' && <Notice tone="success">{t('Completed tasks are immutable.')}</Notice>}
      {notice && <Notice>{notice}</Notice>}
      <form className="aw-form" onSubmit={save} noValidate aria-busy={write.pending}>
        <div className="aw-field"><label htmlFor={id + '-title'}>{t('Task Title')}</label>
          <input id={id + '-title'} value={values.title} maxLength={200} disabled={!editable || write.pending} onChange={event => { setDraft({ ...values, title: event.target.value }); setError(null) }} /></div>
        <div className="aw-form__row">
          <div className="aw-field"><label htmlFor={id + '-eng'}>{t('Site Engineer')}</label>
            <select id={id + '-eng'} value={values.assignee} disabled={!editable || write.pending} onChange={event => setDraft({ ...values, assignee: event.target.value })}>
              <option value="" disabled={status === 'IN_PROGRESS'}>{t('Unassigned')}</option>
              <EngineerOptions engineers={engineers} current={task.assignedToUserId ? { id: task.assignedToUserId, name: task.assigneeName ?? t('Selected Site Engineer') } : null} />
            </select></div>
          <div className="aw-field"><label htmlFor={id + '-due'}>{t('Due date')}</label>
            <input id={id + '-due'} type="date" value={values.dueDate} disabled={!editable || write.pending} onChange={event => { setDraft({ ...values, dueDate: event.target.value }); setError(null) }} /></div>
        </div>
        {error && <p className="aw-field-error" role="alert">{t(error)}</p>}
        {write.error && !stale(write.error) && <Notice tone="error">{t(write.error.message)}</Notice>}
        {write.error?.fields?.includes('assignedToUserId') && <p className="aw-field-error">{t('Select an active Site Engineer who is a member of this Project.')}</p>}
        {editable && <div className="aw-form__actions">
          {draft && <button type="button" className="aw-btn aw-btn--ghost" disabled={write.pending} onClick={() => { setDraft(null); setError(null) }}>{t('Discard changes')}</button>}
          <button type="submit" className="aw-btn aw-btn--primary" disabled={write.pending || !draft}>{write.pending ? t('Saving…') : t('Save Task')}</button></div>}
      </form>
      <Requirements api={api} catalog={catalog} task={task} />
    </>}
  </Drawer>
}

function Requirements({ api, catalog, task }) {
  const id = useId(); const write = useProjectWrite()
  const [page, setPage] = useState(1); const [version, setVersion] = useState(0)
  const read = useProjectRead(useCallback(signal => api.requirements(task.taskId, page, signal), [api, task.taskId, page]), null, undefined, version)
  const [editing, setEditing] = useState(null); const [quantity, setQuantity] = useState(''); const [fieldError, setFieldError] = useState(null)
  const [search, setSearch] = useState(''); const [material, setMaterial] = useState(''); const [newQuantity, setNewQuantity] = useState('')
  const [searchTerm, setSearchTerm] = useState(null)
  const options = useProjectRead(useCallback(signal => searchTerm === null ? Promise.resolve([]) : catalog.materials(searchTerm, signal), [catalog, searchTerm]))
  const operable = task.canOperate && task.status !== 'COMPLETED'
  async function saveQuantity(event, line) {
    event.preventDefault()
    const invalid = quantityError(quantity); setFieldError(invalid); if (invalid) return
    const result = await write.run(signal => api.editRequirement(line.taskMaterialRequirementId, quantity, line.etag, signal))
    if (result.ok) { setEditing(null); setVersion(value => value + 1) }
    else if (stale(result.error)) setVersion(value => value + 1)
  }
  async function add(event) {
    event.preventDefault()
    const invalid = !material ? 'Select a Material.' : quantityError(newQuantity); setFieldError(invalid); if (invalid) return
    const result = await write.run(signal => api.addRequirement(task.taskId, { materialId: material, requiredQuantity: newQuantity }, signal))
    if (result.ok) { setMaterial(''); setNewQuantity(''); setVersion(value => value + 1) }
  }
  return <section className="aw-subsection" aria-labelledby={id}>
    <div className="aw-subsection__head"><h3 id={id}>{t('Material Requirements')}</h3><span className="aw-mono aw-muted">{t('No deletion allowed')}</span></div>
    {read.status === 'loading' && <Loading label={t('material requirements')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && (read.data.data.length ? <ul className="aw-list">{read.data.data.map(line => <li key={line.taskMaterialRequirementId} className="aw-list-row aw-list-row--subtle">
      <span className="aw-strong aw-grow"><bdi>{line.materialName}</bdi></span>
      {editing === line.taskMaterialRequirementId
        ? <form className="aw-inline-form" onSubmit={event => saveQuantity(event, line)} noValidate>
          <label className="sr-only" htmlFor={`${id}-${line.taskMaterialRequirementId}`}>{t('Required quantity for {name}', { name: line.materialName })}</label>
          <input id={`${id}-${line.taskMaterialRequirementId}`} className="aw-qty" inputMode="decimal" value={quantity} onChange={event => { setQuantity(event.target.value); setFieldError(null) }} />
          <span className="aw-mono aw-muted">{line.unit}</span>
          <button type="submit" className="aw-btn aw-btn--primary aw-btn--small" disabled={write.pending}>{t('Save')}</button>
          <button type="button" className="aw-btn aw-btn--ghost aw-btn--small" disabled={write.pending} onClick={() => setEditing(null)}>{t('Cancel')}</button>
        </form>
        : <><span className="aw-mono">{line.requiredQuantity} {line.unit}</span>
          {operable && <button type="button" className="aw-text-btn" disabled={write.pending} onClick={() => { write.clear(); setFieldError(null); setQuantity(line.requiredQuantity); setEditing(line.taskMaterialRequirementId) }}
            aria-label={t('Change quantity of {name}', { name: line.materialName })}>{t('Change quantity')}</button>}</>}
    </li>)}</ul> : <p className="aw-muted">{t('No material requirements linked yet.')}</p>)}
    {read.data && read.data.page.totalPages > 1 && <div className="aw-inline-pager">
      <button type="button" className="aw-text-btn" disabled={page <= 1} onClick={() => setPage(page - 1)}>{t('Previous')}</button>
      <span className="aw-mono">{t('Page {page} of {total}', { page, total: read.data.page.totalPages })}</span>
      <button type="button" className="aw-text-btn" disabled={page >= read.data.page.totalPages} onClick={() => setPage(page + 1)}>{t('Next')}</button></div>}
    {operable && <form className="aw-add-box" onSubmit={add} noValidate aria-busy={write.pending}>
      <p className="aw-label">{t('Add Material Requirement')}</p>
      <div className="aw-inline-form">
        <label className="sr-only" htmlFor={id + '-search'}>{t('Find a Catalog Material')}</label>
        <input id={id + '-search'} type="search" placeholder={t('Search the catalog…')} value={search} onChange={event => setSearch(event.target.value)} />
        <button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={() => setSearchTerm(search.trim())}>{t('Search')}</button>
      </div>
      <div className="aw-form__row">
        <div className="aw-field"><label htmlFor={id + '-material'}>{t('Material')}</label>
          <select id={id + '-material'} value={material} onChange={event => { setMaterial(event.target.value); setFieldError(null) }} disabled={options.status !== 'ready' || !options.data.length}>
            <option value="">{searchTerm === null ? t('Search the catalog first') : options.data?.length ? t('Choose a Material') : t('No materials found')}</option>
            {(options.data ?? []).map(row => <option key={row.materialId} value={row.materialId}>{row.name} ({row.defaultUnit})</option>)}
          </select></div>
        <div className="aw-field"><label htmlFor={id + '-qty'}>{t('Required quantity')}</label>
          <input id={id + '-qty'} inputMode="decimal" value={newQuantity} onChange={event => { setNewQuantity(event.target.value); setFieldError(null) }} /></div>
      </div>
      {options.status === 'error' && <Failure error={options.error} onRetry={options.reload} />}
      <p className="aw-hint">{t('The chosen Material and its Catalog unit become fixed when saved.')}</p>
      <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending}>{write.pending ? t('Saving…') : t('Add Requirement')}</button>
    </form>}
    {fieldError && <p className="aw-field-error" role="alert">{t(fieldError)}</p>}
    {write.error && <Notice tone="error">{t(write.error.message)}</Notice>}
  </section>
}
