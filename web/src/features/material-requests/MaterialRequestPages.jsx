import { TaskSelect } from '../task-management/TaskPages.jsx'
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

const denied = error => [403, 404].includes(error?.status)
const stale = error => [409, 412, 428].includes(error?.status)

function Unavailable({ title, children, href = '/projects', label = 'Back to Projects' }) {
  return <section className="projects-page"><h1>{title}</h1><p>{children}</p><a href={href} onClick={followLink}>{label}</a></section>
}
export function MaterialRequestStatus({ status }) {
  return <span className={`project-status mr-status mr-status--${status.toLowerCase().replaceAll('_', '-')}`}>{statusLabel(status)}</span>
}
function Field({ label, error, hint, children }) {
  const id = useId()
  return <div className="project-field">
    <label htmlFor={id}>{label}</label>
    {children({ id, 'aria-invalid': Boolean(error), 'aria-describedby': [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined })}
    {hint && <p className="project-hint" id={`${id}-hint`}>{hint}</p>}
    {error && <p className="project-field-error" id={`${id}-error`}>{error}</p>}
  </div>
}
const serverField = (error, field) => error?.status === 422 && (error.fields?.includes(field) || !error.fields?.length)

export function ProjectMaterialRequestsRoute({ auth, projectId }) {
  const api = useMemo(() => createMaterialRequestApi(auth.request), [auth.request])
  const tasks = useMemo(() => createTaskApi(auth.request), [auth.request])
  const user = auth.current.user
  if (!canReadMaterialRequests(user)) return <Unavailable title="Material Requests unavailable">Your current role does not include Material Request access.</Unavailable>
  if (!requestIdPattern.test(projectId)) return <Unavailable title="Project unavailable">This Project address is invalid.</Unavailable>
  const reviewer = canReviewMaterialRequests(user)
  return <ProjectMaterialRequestsPage key={`${projectId}:${reviewer}`} api={api} tasks={tasks} projectId={projectId} engineer={canCreateMaterialRequests(user)} reviewer={reviewer} />
}

export function MaterialRequestRoute({ auth, requestId }) {
  const api = useMemo(() => ({
    ...createMaterialRequestApi(auth.request),
    ...createMaterialRequestApprovalApi(auth.request),
  }), [auth.request])
  const tasks = useMemo(() => createTaskApi(auth.request), [auth.request])
  const user = auth.current.user
  if (!canReadMaterialRequests(user)) return <Unavailable title="Material Requests unavailable" href="/" label="Back to account">Your current role does not include Material Request access.</Unavailable>
  if (!requestIdPattern.test(requestId)) return <Unavailable title="Material Request unavailable">This Material Request address is invalid.</Unavailable>
  return <MaterialRequestDetailPage key={requestId} api={api} tasks={tasks} requestId={requestId} user={user} />
}

function ProjectMaterialRequestsPage({ api, tasks, projectId, engineer, reviewer }) {
  const [query, setQuery] = useState({ status: reviewer ? 'PENDING_APPROVAL' : '', page: 1, pageSize: 25 })
  const pendingQueue = reviewer && query.status === 'PENDING_APPROVAL'
  const [creating, setCreating] = useState(false); const [requiredDate, setRequiredDate] = useState(''); const [localError, setLocalError] = useState(null)
  const [taskId, setTaskId] = useState(''); const [showTasks, setShowTasks] = useState(false)
  const createButton = useRef(null); const write = useProjectWrite()
  const onError = useCallback(error => { if (denied(error)) setCreating(false) }, [])
  const load = useCallback(signal => api.list(projectId, query, signal), [api, projectId, query])
  const read = useProjectRead(load, null, onError)
  async function create(event) {
    event.preventDefault(); if (write.pending) return
    const error = requiredDateError(requiredDate); setLocalError(error); if (error) return
    const result = await write.run(signal => api.create(projectId, requiredDate, signal, taskId))
    if (result.ok) navigate('/material-requests/' + result.value.request.materialRequestId)
    else if (denied(result.error)) { setCreating(false); read.fail(result.error) }
  }
  const dateError = localError || (serverField(write.error, 'requiredDate') ? 'Enter a valid date as YYYY-MM-DD.' : null)
  return <section className="projects-page" aria-labelledby="mr-list-title">
    <a className="project-text-link" href={`/projects/${projectId}`} onClick={followLink}>← Back to Project</a>
    <header className="project-page-header"><div><span className="eyebrow">Project</span><h1 id="mr-list-title">Material Requests</h1>
      <p>{engineer ? 'Draft, edit and submit your Material Requests for this Project.' : 'Material Requests raised for this Project. Your access is read-only.'}</p></div>
      {engineer && !denied(read.error) && <button ref={createButton} className="auth-primary" disabled={creating} onClick={() => { write.clear(); setCreating(true) }}>New Material Request</button>}
    </header>
    {creating && engineer && <form className="project-panel" onSubmit={create} noValidate aria-busy={write.pending} aria-labelledby="mr-create-title">
      <h2 id="mr-create-title">New Material Request</h2>
      <p className="project-hint">The request starts as a draft. Add items before submitting it for approval.</p>
      <Field label="Required date (optional)" error={dateError} hint="Leave empty if no date is required yet.">
        {props => <input {...props} type="date" value={requiredDate} disabled={write.pending} onChange={event => { setRequiredDate(event.target.value); setLocalError(null) }} />}
      </Field>
      {showTasks ? <TaskSelect api={tasks} projectId={projectId} value={taskId} onChange={setTaskId} disabled={write.pending} />
        : <button type="button" className="auth-secondary" onClick={() => setShowTasks(true)}>Link a Task</button>}
      {serverField(write.error, 'taskId') && <p className="project-field-error">Choose a Task from this Project.</p>}
      <ProjectNotice error={write.error} />
      <div className="project-actions"><button className="auth-primary" type="submit" disabled={write.pending}>{write.pending ? 'Creating…' : 'Create draft'}</button>
        <button className="auth-secondary" type="button" disabled={write.pending} onClick={() => { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }}>Cancel</button></div>
    </form>}
    <section className="project-panel" aria-label={pendingQueue ? 'Pending approval queue' : 'Request results'}>
      {pendingQueue && <h2>Pending approval queue</h2>}
      <div className="project-filters">
        <div className="project-field"><label htmlFor="mr-status-filter">Status</label>
          <select id="mr-status-filter" value={query.status} onChange={event => setQuery(previous => ({ ...previous, status: event.target.value, page: 1 }))}>
            <option value="">All statuses</option>{statuses.map(status => <option key={status} value={status}>{statusLabel(status)}</option>)}
          </select></div>
      </div>
      <button className="project-refresh" onClick={read.reload}>Refresh Material Requests</button>
      {read.status === 'loading' && <ProjectLoading label="Material Requests" />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && <>
        <p className="project-result-count" role="status">{read.data.page.totalItems} {read.data.page.totalItems === 1 ? 'Material Request' : 'Material Requests'}</p>
        {read.data.data.length ? <ul className="project-grid" aria-label="Material Requests">{read.data.data.map(row => <li key={row.materialRequestId} className="project-card">
          <div><MaterialRequestStatus status={row.status} />
            <h2><a href={`/material-requests/${row.materialRequestId}`} onClick={followLink}>Request by {row.requestedByName}</a></h2></div>
          <p>{row.itemCount} {row.itemCount === 1 ? 'item' : 'items'} · Required {displayRequiredDate(row.requiredDate)}</p>
          <p>Created <ProjectDate value={row.createdAt} /></p>
        </li>)}</ul> : <div className="project-state"><h3>{pendingQueue ? 'No requests pending approval' : 'No Material Requests found'}</h3>
          <p>{pendingQueue ? 'Submitted requests for this Project will appear here.' : query.status ? 'Try another status filter.' : engineer ? 'Create a draft to request Materials for this Project.' : 'Requests will appear when Site Engineers raise them.'}</p></div>}
        <ProjectPagination page={read.data.page} label="Material Requests" onPage={number => setQuery(previous => ({ ...previous, page: number }))} />
      </>}
    </section>
  </section>
}

function MaterialRequestDetailPage({ api, tasks, requestId, user }) {
  const [message, setMessage] = useState(null); const [confirmation, setConfirmation] = useState(null)
  const [dateDraft, setDateDraft] = useState(null); const [editing, setEditing] = useState(null); const [adding, setAdding] = useState(false)
  const [taskDraft, setTaskDraft] = useState(null)
  const write = useProjectWrite(); const title = useRef(null)
  const onError = useCallback(error => { if (denied(error)) { setConfirmation(null); setEditing(null); setAdding(false); setDateDraft(null); setTaskDraft(null); setMessage(null) } }, [])
  const load = useCallback(signal => api.detail(requestId, signal), [api, requestId])
  const read = useProjectRead(load, null, onError)
  const request = read.status === 'ready' ? read.data.request : null
  const editable = request ? canEditMaterialRequest(user, request) : false
  const manager = canReviewMaterialRequests(user)
  const originator = request?.requestedByUserId === user.id?.toLowerCase()
  const showHistory = request && request.status !== 'DRAFT' && (manager || (originator && user.roles.includes('SITE_ENGINEER')))

  async function perform(action, success) {
    setMessage(null)
    const result = await write.run(signal => action(read.data.etag, signal))
    if (result.ok) { read.replace(result.value); success?.(result.value); return true }
    setConfirmation(null)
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
    {request ? <a className="project-text-link" href={`/projects/${request.projectId}/material-requests`} onClick={followLink}>← Back to Material Requests</a>
      : <a className="project-text-link" href="/projects" onClick={followLink}>← Back to Projects</a>}
    {read.status === 'loading' && <ProjectLoading label="Material Request" />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {message && <ProjectNotice>{message}</ProjectNotice>}
    {request && !editing && !adding && <ProjectNotice error={write.error} />}
    {request && <>
      <header className="project-page-header"><div><MaterialRequestStatus status={request.status} />
        <h1 ref={title} tabIndex={-1}>Material Request</h1>
        <p>Requested by {request.requestedByName} · Created <ProjectDate value={request.createdAt} /></p></div>
        {editable && <div className="project-actions"><button className="auth-primary" disabled={write.pending || !request.items.length} onClick={() => { write.clear(); setConfirmation({ kind: 'submit' }) }}>Submit for approval</button></div>}
      </header>
      {editable && !request.items.length && <p className="project-hint">Add at least one item before submitting.</p>}
      {!editable && <p className="project-readonly">{['DRAFT', 'MODIFICATION_REQUESTED'].includes(request.status)
        ? 'You have read-only access to this request.' : `This request is ${statusLabel(request.status).toLowerCase()} and its content is read-only.`}</p>}

      <section className="project-panel" aria-labelledby="mr-date-title"><h2 id="mr-date-title">Required date</h2>
        {dateDraft === null ? <div className="mr-inline"><p>{displayRequiredDate(request.requiredDate)}</p>
          {editable && <button className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setDateDraft(request.requiredDate ?? '') }}>Change required date</button>}</div>
          : <form onSubmit={saveDate} noValidate aria-busy={write.pending}>
            <Field label="Required date" error={requiredDateError(dateDraft) || (serverField(write.error, 'requiredDate') ? 'Enter a valid date as YYYY-MM-DD.' : null)} hint="Leave empty to clear the date.">
              {props => <input {...props} type="date" value={dateDraft} disabled={write.pending} onChange={event => setDateDraft(event.target.value)} />}
            </Field>
            <ProjectNotice error={write.error} />
            <div className="project-actions"><button className="auth-primary" type="submit" disabled={write.pending}>{write.pending ? 'Saving…' : 'Save date'}</button>
              <button className="auth-secondary" type="button" disabled={write.pending} onClick={() => { setDateDraft(null); write.clear() }}>Cancel</button></div>
          </form>}
      </section>

      <section className="project-panel" aria-labelledby="mr-task-title">
        <h2 id="mr-task-title">Linked Task</h2>
        {request.taskId ? <a href={'/tasks/' + request.taskId} onClick={followLink}>Open linked Task</a> : <p>No linked Task.</p>}
        {editable && request.status === 'DRAFT' && (taskDraft === null
          ? <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setTaskDraft(request.taskId ?? '') }}>Change linked Task</button>
          : <form onSubmit={event => { event.preventDefault(); perform((etag, signal) => api.updateTask(requestId, taskDraft, etag, signal),
            () => { setTaskDraft(null); setMessage('Linked Task saved.') }) }}>
            <TaskSelect api={tasks} projectId={request.projectId} value={taskDraft} onChange={setTaskDraft} disabled={write.pending} />
            {serverField(write.error, 'taskId') && <p className="project-field-error">Choose a Task from this Project.</p>}
            <div className="project-actions">
              <button type="submit" className="auth-primary" disabled={write.pending}>Save linked Task</button>
              <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { setTaskDraft(null); write.clear() }}>Cancel</button>
            </div>
          </form>)}
      </section>

      <section className="project-panel" aria-labelledby="mr-items-title">
        <div className="project-section-header"><h2 id="mr-items-title">Items</h2>
          {editable && <button className="auth-secondary" aria-expanded={adding} disabled={write.pending} onClick={() => { write.clear(); setEditing(null); setAdding(value => !value) }}>{adding ? 'Close Material picker' : 'Add item'}</button>}</div>
        {adding && editable && <AddItemForm api={api} request={request} pending={write.pending} error={write.error}
          onAdd={values => perform((etag, signal) => api.addItem(requestId, values, etag, signal), () => { setAdding(false); setMessage('Item added.') })}
          onCancel={() => { setAdding(false); write.clear() }} />}
        {request.items.length ? <ul className="project-member-list" aria-label="Requested items">{request.items.map(line => <li key={line.materialRequestItemId} className="mr-item">
          {editing === line.materialRequestItemId
            ? <ItemForm key={line.materialRequestItemId} initial={line} title={line.materialName} submitLabel="Save item" pending={write.pending} error={write.error}
              onSubmit={values => perform((etag, signal) => api.changeItem(requestId, line.materialRequestItemId, values, etag, signal), () => { setEditing(null); setMessage('Item saved.') })}
              onCancel={() => { setEditing(null); write.clear() }} />
            : <>
              <div className="project-person"><strong>{line.materialName}</strong>
                <p><span className="mr-quantity">{line.requestedQuantity}</span> {line.unit}</p>
                {line.specification && <p className="mr-specification">{line.specification}</p>}</div>
              {editable && <div className="project-actions">
                <button className="auth-secondary" disabled={write.pending} aria-label={`Edit ${line.materialName}`} onClick={() => { write.clear(); setAdding(false); setEditing(line.materialRequestItemId) }}>Edit</button>
                <button className="auth-secondary project-remove" disabled={write.pending} aria-label={`Remove ${line.materialName}`} onClick={() => { write.clear(); setConfirmation({ kind: 'remove', item: line }) }}>Remove</button>
              </div>}
            </>}
        </li>)}</ul> : <p className="project-state">No items yet.</p>}
      </section>
      {manager && !originator && request.status === 'PENDING_APPROVAL' &&
        <MaterialRequestDecisionPanel api={api} requestId={requestId} initial={read.data} onDecisionSaved={read.replace} />}
      {showHistory && <MaterialRequestHistoryPanel key={read.data.etag} api={api} requestId={requestId} />}
    </>}
    {confirmation?.kind === 'submit' && <ProjectConfirm title="Submit for approval?" confirmLabel="Submit request" pending={write.pending} onConfirm={submit} onCancel={() => setConfirmation(null)}>
      <p>Submit this request with {request.items.length} {request.items.length === 1 ? 'item' : 'items'}? You cannot edit it while it is pending approval.</p></ProjectConfirm>}
    {confirmation?.kind === 'remove' && <ProjectConfirm title="Remove item?" confirmLabel="Remove item" pending={write.pending} onConfirm={remove} onCancel={() => setConfirmation(null)}>
      <p>Remove {confirmation.item.materialName} from this request?</p></ProjectConfirm>}
  </section>
}

function AddItemForm({ api, request, pending, error, onAdd, onCancel }) {
  const [search, setSearch] = useState(''); const [applied, setApplied] = useState(''); const [material, setMaterial] = useState(null)
  const load = useCallback(signal => api.materials(applied, signal), [api, applied])
  const read = useProjectRead(load)
  const requested = new Set(request.items.map(line => line.materialId))
  return <section className="project-picker" aria-labelledby="mr-picker-title"><h3 id="mr-picker-title">Add a Material</h3>
    {!material ? <>
      <form className="project-filters" role="search" onSubmit={event => { event.preventDefault(); setApplied(search.trim()) }}>
        <div className="project-field project-search"><label htmlFor="mr-material-search">Search Materials</label>
          <div className="project-search-input"><input id="mr-material-search" type="search" maxLength={200} value={search} onChange={event => setSearch(event.target.value)} /><button className="auth-secondary" type="submit">Search</button></div></div>
      </form>
      {read.status === 'loading' && <ProjectLoading label="Materials" />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {read.status === 'ready' && (read.data.length ? <ul className="project-member-list" aria-label="Catalog Materials">{read.data.map(value => <li key={value.materialId}>
        <div className="project-person"><strong>{value.name}</strong><p>{value.materialCategoryName} · {value.defaultUnit}</p></div>
        {requested.has(value.materialId) ? <span className="project-hint">Already requested</span>
          : <button className="auth-secondary" aria-label={`Choose ${value.name}`} onClick={() => setMaterial(value)}>Choose</button>}
      </li>)}</ul> : <p className="project-state">No Materials match this search.</p>)}
      <div className="project-actions"><button className="auth-secondary" type="button" onClick={onCancel}>Cancel</button></div>
    </> : <ItemForm title={material.name} unit={material.defaultUnit} submitLabel="Add item" pending={pending} error={error}
      onSubmit={values => onAdd({ materialId: material.materialId, ...values })} onCancel={() => setMaterial(null)} cancelLabel="Choose another Material" />}
  </section>
}

function ItemForm({ title, unit, initial, submitLabel, pending, error, onSubmit, onCancel, cancelLabel = 'Cancel' }) {
  const [quantity, setQuantity] = useState(initial?.requestedQuantity ?? ''); const [specification, setSpecification] = useState(initial?.specification ?? '')
  const [touched, setTouched] = useState(false); const input = useRef(null)
  useEffect(() => { input.current?.focus() }, [])
  const quantityMessage = (touched && quantityError(quantity)) || (serverField(error, 'requestedQuantity') ? quantityError('0') : null)
  const specificationMessage = specificationError(specification) || (serverField(error, 'specification') ? 'Use valid text of up to 2000 characters.' : null)
  function submit(event) {
    event.preventDefault(); setTouched(true); if (pending) return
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
    <strong>{title}{unit ? ` (${unit})` : ''}</strong>
    <Field label={`Quantity${unit ? ` in ${unit}` : ''}`} error={quantityMessage} hint="Greater than 0; up to 3 decimal places.">
      {props => <input {...props} ref={input} inputMode="decimal" autoComplete="off" value={quantity} disabled={pending} onChange={event => setQuantity(event.target.value)} />}
    </Field>
    <Field label="Specification (optional)" error={specificationMessage} hint={`Up to ${specificationLimit} characters.`}>
      {props => <textarea {...props} rows={3} value={specification} disabled={pending} onChange={event => setSpecification(event.target.value)} />}
    </Field>
    <ProjectNotice error={error} />
    <div className="project-actions"><button className="auth-primary" type="submit" disabled={pending}>{pending ? 'Saving…' : submitLabel}</button>
      <button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>{cancelLabel}</button></div>
  </form>
}
