import { TaskSelect } from '../task-management/TaskPages.jsx'
import { createProjectApi } from '../project-management/projectApi.js'
import { createTaskApi } from '../task-management/taskApi.js'
import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { ProjectConfirm, ProjectDate, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { createMaterialRequestApi, createMaterialRequestApprovalApi } from './materialRequestApi.js'
import { MaterialRequestDecisionPanel, MaterialRequestHistoryPanel } from './MaterialRequestApprovalPanels.jsx'
import {
  canCreateMaterialRequests, canEditMaterialRequest, canReadMaterialRequests, canReviewMaterialRequests, displayRequiredDate, normalizeSpecification,
  quantityError, requestIdPattern, requiredDateError, specificationError, specificationLimit, statusLabel, statuses,
} from './materialRequestValidation.js'
import './material-requests.css'
import { t } from '../../i18n/i18n.js'
import { EmptyState } from '../../components/EmptyState.jsx'

const denied = error => [403, 404].includes(error?.status)
const stale = error => [409, 412, 428].includes(error?.status)

function useMaterialRequestProject(projects, projectId) {
  const load = useCallback(signal => projectId ? projects.detail(projectId, signal) : null, [projects, projectId])
  const project = useProjectRead(load)
  const active = project.data?.project.status === 'ACTIVE'
  // A fresh scoped read is required before sending a write. The command still uses the request's ETag.
  async function check(signal) {
    try {
      const latest = await load(signal)
      if (signal.aborted) return false
      project.replace(latest)
      return latest?.project.status === 'ACTIVE'
    } catch (error) {
      if (!signal.aborted && error.name !== 'AbortError') project.fail(error)
      return false
    }
  }
  return { ...project, active, check }
}

function ProjectWriteNotice({ project }) {
  if (project.active) return null
  if (project.status === 'loading') return <ProjectLoading label={t('Project status')} />
  return <>
    <ProjectNotice>{project.status === 'error'
      ? t('Project status could not be checked. Reload and try again.')
      : t('This Project is completed. Material Requests are read-only.')}</ProjectNotice>
    {project.status === 'error' && <button className="project-refresh" onClick={project.reload}>{t('Reload Project status')}</button>}
  </>
}

function Unavailable({ title, children, href = '/projects', label = 'Back to Projects' }) {
  return <section className="projects-page"><h1>{t(title)}</h1><p>{children}</p><a href={href} onClick={followLink}>{t(label)}</a></section>
}
export function MaterialRequestStatus({ status }) {
  return <span className={`project-status mr-status mr-status--${status.toLowerCase().replaceAll('_', '-')}`}>{t(statusLabel(status))}</span>
}
function Field({ label, error, hint, children }) {
  const id = useId()
  return <div className="project-field">
    <label htmlFor={id}>{t(label)}</label>
    {children({ id, 'aria-invalid': Boolean(error), 'aria-describedby': [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined })}
    {hint && <p className="project-hint" id={`${id}-hint`}>{t(hint)}</p>}
    {error && <p className="project-field-error" id={`${id}-error`}>{t(error)}</p>}
  </div>
}
const serverField = (error, field) => error?.status === 422 && (error.fields?.includes(field) || !error.fields?.length)

export function ProjectMaterialRequestsRoute({ auth, projectId }) {
  const api = useMemo(() => createMaterialRequestApi(auth.request), [auth.request])
  const tasks = useMemo(() => createTaskApi(auth.request), [auth.request])
  const projects = useMemo(() => createProjectApi(auth.request), [auth.request])
  const user = auth.current.user
  if (!canReadMaterialRequests(user)) return <Unavailable title={t("Material Requests unavailable")}>{t("Your current role does not include Material Request access.")}</Unavailable>
  if (!requestIdPattern.test(projectId)) return <Unavailable title={t("Project unavailable")}>{t("This Project address is invalid.")}</Unavailable>
  const reviewer = canReviewMaterialRequests(user)
  return <ProjectMaterialRequestsPage key={`${projectId}:${reviewer}`} api={api} tasks={tasks} projects={projects} projectId={projectId} engineer={canCreateMaterialRequests(user)} reviewer={reviewer} />
}

export function MaterialRequestRoute({ auth, requestId }) {
  const api = useMemo(() => ({
    ...createMaterialRequestApi(auth.request),
    ...createMaterialRequestApprovalApi(auth.request),
  }), [auth.request])
  const tasks = useMemo(() => createTaskApi(auth.request), [auth.request])
  const projects = useMemo(() => createProjectApi(auth.request), [auth.request])
  const user = auth.current.user
  if (!canReadMaterialRequests(user)) return <Unavailable title={t("Material Requests unavailable")} href="/" label={t("Back to account")}>{t("Your current role does not include Material Request access.")}</Unavailable>
  if (!requestIdPattern.test(requestId)) return <Unavailable title={t("Material Request unavailable")}>{t("This Material Request address is invalid.")}</Unavailable>
  return <MaterialRequestDetailPage key={requestId} api={api} tasks={tasks} projects={projects} requestId={requestId} user={user} />
}

function ProjectMaterialRequestsPage({ api, tasks, projects, projectId, engineer, reviewer }) {
  const [query, setQuery] = useState({ status: reviewer ? 'PENDING_APPROVAL' : '', page: 1, pageSize: 25 })
  const pendingQueue = reviewer && query.status === 'PENDING_APPROVAL'
  const [creating, setCreating] = useState(false); const [requiredDate, setRequiredDate] = useState(''); const [localError, setLocalError] = useState(null)
  const [taskId, setTaskId] = useState(''); const [showTasks, setShowTasks] = useState(false)
  const createButton = useRef(null); const write = useProjectWrite()
  const onError = useCallback(error => { if (denied(error)) setCreating(false) }, [])
  const load = useCallback(signal => api.list(projectId, query, signal), [api, projectId, query])
  const read = useProjectRead(load, null, onError)
  const project = useMaterialRequestProject(projects, engineer ? projectId : null)
  const createDisabled = write.pending || !project.active
  async function create(event) {
    event.preventDefault(); if (createDisabled) return
    const error = requiredDateError(requiredDate); setLocalError(error); if (error) return
    const result = await write.run(async signal => await project.check(signal)
      ? api.create(projectId, requiredDate, signal, taskId) : null)
    if (result.value) navigate('/material-requests/' + result.value.request.materialRequestId)
    else if (denied(result.error)) { setCreating(false); read.fail(result.error) }
    else if (result.error?.code === 'MATERIAL_REQUEST_INVALID_TRANSITION') project.reload()
  }
  const dateError = localError || (serverField(write.error, 'requiredDate') ? 'Enter a valid date as YYYY-MM-DD.' : null)
  return <section className="projects-page" aria-labelledby="mr-list-title">
    <a className="project-text-link" href={`/projects/${projectId}`} onClick={followLink}>{t("← Back to Project")}</a>
    <header className="project-page-header"><div><span className="eyebrow">{t("Project")}</span><h1 id="mr-list-title">{t("Material Requests")}</h1>
      <p>{engineer ? t('Draft, edit and submit your Material Requests for this Project.') : t('Material Requests raised for this Project. Your access is read-only.')}</p></div>
      {engineer && project.active && !denied(read.error) && <button ref={createButton} className="auth-primary" disabled={creating} onClick={() => { write.clear(); setCreating(true) }}>{t("New Material Request")}</button>}
    </header>
    {engineer && <ProjectWriteNotice project={project} />}
    {creating && engineer && <form className="project-panel" onSubmit={create} noValidate aria-busy={write.pending} aria-labelledby="mr-create-title">
      <h2 id="mr-create-title">{t("New Material Request")}</h2>
      <p className="project-hint">{t("The request starts as a draft. Add items before submitting it for approval.")}</p>
      <Field label={t("Required date (optional)")} error={dateError} hint={t("Leave empty if no date is required yet.")}>
        {props => <input {...props} type="date" value={requiredDate} disabled={createDisabled} onChange={event => { setRequiredDate(event.target.value); setLocalError(null) }} />}
      </Field>
      {showTasks ? <TaskSelect api={tasks} projectId={projectId} value={taskId} onChange={setTaskId} disabled={createDisabled} />
        : <button type="button" className="auth-secondary" disabled={createDisabled} onClick={() => setShowTasks(true)}>{t("Link a Task")}</button>}
      {serverField(write.error, 'taskId') && <p className="project-field-error">{t("Choose a Task from this Project.")}</p>}
      <ProjectNotice error={write.error} />
      <div className="project-actions"><button className="auth-primary" type="submit" disabled={createDisabled}>{write.pending ? t('Creating…') : t('Create draft')}</button>
        <button className="auth-secondary" type="button" disabled={write.pending} onClick={() => { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }}>{t("Cancel")}</button></div>
    </form>}
    <section className="project-panel" aria-label={pendingQueue ? t('Pending approval queue') : t('Request results')}>
      {pendingQueue && <h2>{t("Pending approval queue")}</h2>}
      <div className="project-filters">
        <div className="project-field"><label htmlFor="mr-status-filter">{t("Status")}</label>
          <select id="mr-status-filter" value={query.status} onChange={event => setQuery(previous => ({ ...previous, status: event.target.value, page: 1 }))}>
            <option value="">{t("All statuses")}</option>{statuses.map(status => <option key={status} value={status}>{t(statusLabel(status))}</option>)}
          </select></div>
      </div>
      <button className="project-refresh" disabled={write.pending} onClick={() => { if (engineer) project.reload(); read.reload() }}>{t("Refresh Material Requests")}</button>
      {read.status === 'loading' && <ProjectLoading label={t("Material Requests")} />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && <>
        <p className="project-result-count" role="status">{read.data.page.totalItems} {read.data.page.totalItems === 1 ? t('Material Request') : t('Material Requests')}</p>
        {read.data.data.length ? <ul className="project-grid" aria-label={t("Material Requests")}>{read.data.data.map(row => <li key={row.materialRequestId} className="project-card">
          <div><MaterialRequestStatus status={row.status} />
            <h2><a href={`/material-requests/${row.materialRequestId}`} onClick={followLink}>{t("Request by")}{' '}{row.requestedByName}</a></h2></div>
          <p>{t(row.itemCount === 1 ? '{count} item' : '{count} items', { count: row.itemCount })}{' '}{t("· Required")}{' '}{displayRequiredDate(row.requiredDate)}</p>
          <p>{t("Created")}{' '}<ProjectDate value={row.createdAt} /></p>
        </li>)}</ul> : <EmptyState as="h3" variant={query.status ? 'search' : 'records'} title={pendingQueue ? t('No requests pending approval') : t('No Material Requests found')}
          message={pendingQueue ? t('Submitted requests for this Project will appear here.') : query.status ? t('Try another status filter.') : engineer && project.active ? t('Create a draft to request Materials for this Project.') : t('Requests will appear when Site Engineers raise them.')} />}
        <ProjectPagination page={read.data.page} label={t("Material Requests")} onPage={number => setQuery(previous => ({ ...previous, page: number }))} />
      </>}
    </section>
  </section>
}

function MaterialRequestDetailPage({ api, tasks, projects, requestId, user }) {
  const [message, setMessage] = useState(null); const [confirmation, setConfirmation] = useState(null)
  const [dateDraft, setDateDraft] = useState(null); const [editing, setEditing] = useState(null); const [adding, setAdding] = useState(false)
  const [taskDraft, setTaskDraft] = useState(null)
  const write = useProjectWrite(); const title = useRef(null)
  const onError = useCallback(error => { if (denied(error)) { setConfirmation(null); setEditing(null); setAdding(false); setDateDraft(null); setTaskDraft(null); setMessage(null) } }, [])
  const load = useCallback(signal => api.detail(requestId, signal), [api, requestId])
  const read = useProjectRead(load, null, onError)
  const request = read.status === 'ready' ? read.data.request : null
  const author = request ? canEditMaterialRequest(user, request) : false
  const manager = canReviewMaterialRequests(user)
  const originator = request?.requestedByUserId === user.id?.toLowerCase()
  const canDecide = manager && !originator && request?.status === 'PENDING_APPROVAL'
  const project = useMaterialRequestProject(projects, author || canDecide ? request.projectId : null)
  const editable = author && project.active
  const writeDisabled = write.pending || !editable
  const showHistory = request && request.status !== 'DRAFT' && (manager || (originator && user.roles.includes('SITE_ENGINEER')))

  async function perform(action, success) {
    if (writeDisabled) return false
    const etag = read.data.etag
    setMessage(null)
    const result = await write.run(async signal => await project.check(signal) ? action(etag, signal) : null)
    if (result.value) { read.replace(result.value); success?.(result.value); return true }
    setConfirmation(null)
    if (result.error?.code === 'MATERIAL_REQUEST_INVALID_TRANSITION') project.reload()
    if (denied(result.error) && result.error.status === 404) read.fail(result.error)
    else if (stale(result.error)) { refresh(); setMessage('The latest version is being loaded. Your unsaved input is kept; review it before trying again.') }
    return false
  }
  // Background refresh keeps open forms (and their unsaved input) mounted, unlike a full reload.
  async function refresh() {
    try { read.replace(await api.detail(requestId)) }
    catch (error) { if (error.name !== 'AbortError') read.fail(error) }
  }
  const saveDate = event => {
    event.preventDefault()
    if (requiredDateError(dateDraft)) return
    perform((etag, signal) => api.updateRequiredDate(requestId, dateDraft, etag, signal), () => { setDateDraft(null); setMessage('Required date saved.') })
  }
  const submit = () => perform((etag, signal) => api.submit(requestId, etag, signal), () => {
    setConfirmation(null); setEditing(null); setAdding(false); setDateDraft(null)
    setMessage('Submitted for approval. The request is now read-only.'); requestAnimationFrame(() => title.current?.focus())
  })
  const remove = () => perform((etag, signal) => api.removeItem(requestId, confirmation.item.materialRequestItemId, etag, signal), () => { setConfirmation(null); setMessage('Item removed.') })

  return <section className="projects-page">
    {request ? <a className="project-text-link" href={`/projects/${request.projectId}/material-requests`} onClick={followLink}>{t("← Back to Material Requests")}</a>
      : <a className="project-text-link" href="/projects" onClick={followLink}>{t("← Back to Projects")}</a>}
    {read.status === 'loading' && <ProjectLoading label={t("Material Request")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {message && <ProjectNotice>{t(message)}</ProjectNotice>}
    {request && !editing && !adding && <ProjectNotice error={write.error} />}
    {request && <>
      <header className="project-page-header"><div><MaterialRequestStatus status={request.status} />
        <h1 ref={title} tabIndex={-1}>{t("Material Request")}</h1>
        <p>{t("Requested by")}{' '}{request.requestedByName}{' '}{t("· Created")}{' '}<ProjectDate value={request.createdAt} /></p></div>
        {editable && <div className="project-actions"><button className="auth-primary" disabled={write.pending || !request.items.length} onClick={() => { write.clear(); setConfirmation({ kind: 'submit' }) }}>{t("Submit for approval")}</button></div>}
      </header>
      {editable && !request.items.length && <p className="project-hint">{t("Add at least one item before submitting.")}</p>}
      {(author || canDecide) && <ProjectWriteNotice project={project} />}
      {!author && !canDecide && <p className="project-readonly">{['DRAFT', 'MODIFICATION_REQUESTED'].includes(request.status)
        ? t('You have read-only access to this request.') : t('This request is {status} and its content is read-only.', { status: t(statusLabel(request.status)).toLowerCase() })}</p>}

      <section className="project-panel" aria-labelledby="mr-date-title"><h2 id="mr-date-title">{t("Required date")}</h2>
        {dateDraft === null ? <div className="mr-inline"><p>{displayRequiredDate(request.requiredDate)}</p>
          {editable && <button className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setDateDraft(request.requiredDate ?? '') }}>{t("Change required date")}</button>}</div>
          : <form onSubmit={saveDate} noValidate aria-busy={write.pending}>
            <Field label={t("Required date")} error={requiredDateError(dateDraft) || (serverField(write.error, 'requiredDate') ? 'Enter a valid date as YYYY-MM-DD.' : null)} hint={t("Leave empty to clear the date.")}>
              {props => <input {...props} type="date" value={dateDraft} disabled={writeDisabled} onChange={event => setDateDraft(event.target.value)} />}
            </Field>
            <ProjectNotice error={write.error} />
            <div className="project-actions"><button className="auth-primary" type="submit" disabled={writeDisabled}>{write.pending ? t('Saving…') : t('Save date')}</button>
              <button className="auth-secondary" type="button" disabled={write.pending} onClick={() => { setDateDraft(null); write.clear() }}>{t("Cancel")}</button></div>
          </form>}
      </section>

      <section className="project-panel" aria-labelledby="mr-task-title">
        <h2 id="mr-task-title">{t("Linked Task")}</h2>
        {request.taskId ? <a href={'/tasks/' + request.taskId} onClick={followLink}>{t("Open linked Task")}</a> : <p>{t("No linked Task.")}</p>}
        {taskDraft === null
          ? editable && request.status === 'DRAFT' && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setTaskDraft(request.taskId ?? '') }}>{t("Change linked Task")}</button>
          : <form onSubmit={event => { event.preventDefault(); perform((etag, signal) => api.updateTask(requestId, taskDraft, etag, signal),
            () => { setTaskDraft(null); setMessage('Linked Task saved.') }) }}>
            <TaskSelect api={tasks} projectId={request.projectId} value={taskDraft} onChange={setTaskDraft} disabled={writeDisabled} />
            {serverField(write.error, 'taskId') && <p className="project-field-error">{t("Choose a Task from this Project.")}</p>}
            <div className="project-actions">
              <button type="submit" className="auth-primary" disabled={writeDisabled}>{t("Save linked Task")}</button>
              <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { setTaskDraft(null); write.clear() }}>{t("Cancel")}</button>
            </div>
          </form>}
      </section>

      <section className="project-panel" aria-labelledby="mr-items-title">
        <div className="project-section-header"><h2 id="mr-items-title">{t("Items")}</h2>
          {editable && <button className="auth-secondary" aria-expanded={adding} disabled={write.pending} onClick={() => { write.clear(); setEditing(null); setAdding(value => !value) }}>{adding ? t('Close Material picker') : t('Add item')}</button>}</div>
        {adding && <AddItemForm api={api} request={request} pending={write.pending} disabled={writeDisabled} error={write.error}
          onAdd={values => perform((etag, signal) => api.addItem(requestId, values, etag, signal), () => { setAdding(false); setMessage('Item added.') })}
          onCancel={() => { setAdding(false); write.clear() }} />}
        {request.items.length ? <ul className="project-member-list" aria-label={t("Requested items")}>{request.items.map(line => <li key={line.materialRequestItemId} className="mr-item">
          {editing === line.materialRequestItemId
            ? <ItemForm key={line.materialRequestItemId} initial={line} title={line.materialName} submitLabel={t("Save item")} pending={write.pending} disabled={writeDisabled} error={write.error}
              onSubmit={values => perform((etag, signal) => api.changeItem(requestId, line.materialRequestItemId, values, etag, signal), () => { setEditing(null); setMessage('Item saved.') })}
              onCancel={() => { setEditing(null); write.clear() }} />
            : <>
              <div className="project-person"><strong>{line.materialName}</strong>
                <p><span className="mr-quantity">{line.requestedQuantity}</span> {line.unit}</p>
                {line.specification && <p className="mr-specification">{line.specification}</p>}</div>
              {editable && <div className="project-actions">
                <button className="auth-secondary" disabled={write.pending} aria-label={t('Edit {name}', { name: line.materialName })} onClick={() => { write.clear(); setAdding(false); setEditing(line.materialRequestItemId) }}>{t("Edit")}</button>
                <button className="auth-secondary project-remove" disabled={write.pending} aria-label={t('Remove {name}', { name: line.materialName })} onClick={() => { write.clear(); setConfirmation({ kind: 'remove', item: line }) }}>{t("Remove")}</button>
              </div>}
            </>}
        </li>)}</ul> : <p className="project-state">{t("No items yet.")}</p>}
      </section>
      {canDecide && <MaterialRequestDecisionPanel api={api} requestId={requestId} initial={read.data}
        project={project} onDecisionSaved={read.replace} />}
      {showHistory && <MaterialRequestHistoryPanel key={read.data.etag} api={api} requestId={requestId} />}
    </>}
    {editable && confirmation?.kind === 'submit' && <ProjectConfirm title={t("Submit for approval?")} confirmLabel={t("Submit request")} pending={write.pending} onConfirm={submit} onCancel={() => setConfirmation(null)}>
      <p>{t(request.items.length === 1 ? 'Submit this request with {count} item? You cannot edit it while it is pending approval.' : 'Submit this request with {count} items? You cannot edit it while it is pending approval.', { count: request.items.length })}</p></ProjectConfirm>}
    {editable && confirmation?.kind === 'remove' && <ProjectConfirm title={t("Remove item?")} confirmLabel={t("Remove item")} pending={write.pending} onConfirm={remove} onCancel={() => setConfirmation(null)}>
      <p>{t('Remove {name} from this request?', { name: confirmation.item.materialName })}</p></ProjectConfirm>}
  </section>
}

function AddItemForm({ api, request, pending, disabled, error, onAdd, onCancel }) {
  const [search, setSearch] = useState(''); const [applied, setApplied] = useState(''); const [material, setMaterial] = useState(null)
  const load = useCallback(signal => api.materials(applied, signal), [api, applied])
  const read = useProjectRead(load)
  const requested = new Set(request.items.map(line => line.materialId))
  return <section className="project-picker" aria-labelledby="mr-picker-title"><h3 id="mr-picker-title">{t("Add a Material")}</h3>
    {!material ? <>
      <form className="project-filters" role="search" onSubmit={event => { event.preventDefault(); if (!disabled) setApplied(search.trim()) }}>
        <div className="project-field project-search"><label htmlFor="mr-material-search">{t("Search Materials")}</label>
          <div className="project-search-input"><input id="mr-material-search" type="search" maxLength={200} value={search} disabled={disabled} onChange={event => setSearch(event.target.value)} /><button className="auth-secondary" type="submit" disabled={disabled}>{t("Search")}</button></div></div>
      </form>
      {read.status === 'loading' && <ProjectLoading label={t("Materials")} />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && (read.data.length ? <ul className="project-member-list" aria-label={t("Catalog Materials")}>{read.data.map(value => <li key={value.materialId}>
        <div className="project-person"><strong>{value.name}</strong><p>{value.materialCategoryName} · {value.defaultUnit}</p></div>
        {requested.has(value.materialId) ? <span className="project-hint">{t("Already requested")}</span>
          : <button className="auth-secondary" aria-label={t('Choose {label}', { label: value.name })} disabled={disabled} onClick={() => setMaterial(value)}>{t("Choose")}</button>}
      </li>)}</ul> : <p className="project-state">{t("No Materials match this search.")}</p>)}
      <div className="project-actions"><button className="auth-secondary" type="button" onClick={onCancel}>{t("Cancel")}</button></div>
    </> : <ItemForm title={material.name} unit={material.defaultUnit} submitLabel={t("Add item")} pending={pending} disabled={disabled} error={error}
      onSubmit={values => onAdd({ materialId: material.materialId, ...values })} onCancel={() => setMaterial(null)} cancelLabel={t("Choose another Material")} />}
  </section>
}

function ItemForm({ title, unit, initial, submitLabel, pending, disabled, error, onSubmit, onCancel, cancelLabel = 'Cancel' }) {
  const [quantity, setQuantity] = useState(initial?.requestedQuantity ?? ''); const [specification, setSpecification] = useState(initial?.specification ?? '')
  const [touched, setTouched] = useState(false); const input = useRef(null)
  useEffect(() => { input.current?.focus() }, [])
  const quantityMessage = (touched && quantityError(quantity)) || (serverField(error, 'requestedQuantity') ? quantityError('0') : null)
  const specificationMessage = specificationError(specification) || (serverField(error, 'specification') ? 'Use valid text of up to 2000 characters.' : null)
  function submit(event) {
    event.preventDefault(); setTouched(true); if (disabled) return
    if (quantityError(quantity) || specificationError(specification)) { input.current?.focus(); return }
    const values = { requestedQuantity: quantity, specification: normalizeSpecification(specification) }
    if (initial) { // PATCH sends only what changed; an unchanged form still round-trips as a no-op.
      const changes = {}
      if (values.requestedQuantity !== initial.requestedQuantity) changes.requestedQuantity = values.requestedQuantity
      if (values.specification !== initial.specification) changes.specification = values.specification
      onSubmit(Object.keys(changes).length ? changes : { requestedQuantity: values.requestedQuantity })
    } else onSubmit(values)
  }
  return <form className="mr-item-form" onSubmit={submit} noValidate aria-busy={pending} aria-label={`${submitLabel}: ${title}`}>
    <strong>{t(title)}{unit ? ` (${unit})` : ''}</strong>
    <Field label={`Quantity${unit ? ` in ${unit}` : ''}`} error={quantityMessage} hint={t("Greater than 0; up to 3 decimal places.")}>
      {props => <input {...props} ref={input} inputMode="decimal" autoComplete="off" value={quantity} disabled={disabled} onChange={event => setQuantity(event.target.value)} />}
    </Field>
    <Field label={t("Specification (optional)")} error={specificationMessage} hint={`Up to ${specificationLimit} characters.`}>
      {props => <textarea {...props} rows={3} value={specification} disabled={disabled} onChange={event => setSpecification(event.target.value)} />}
    </Field>
    <ProjectNotice error={error} />
    <div className="project-actions"><button className="auth-primary" type="submit" disabled={disabled}>{pending ? t('Saving…') : t(submitLabel)}</button>
      <button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>{t(cancelLabel)}</button></div>
  </form>
}
