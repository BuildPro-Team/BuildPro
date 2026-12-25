import { useCallback, useId, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { quantityError } from '../material-requests/materialRequestValidation.js'
import { taskStatuses } from '../task-management/taskApi.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { t } from '../../i18n/i18n.js'
import { Avatar, Day, Dialog, Drawer, Empty, Eyebrow, Failure, LinkButton, Loading, Notice, Pager, Pill } from '../manager-workspace/ManagerKit.jsx'
import { isMine, isOverdue, utcToday } from './siteModel.js'
import { IllustrativeTag, MaterialVisual, SiteVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const steps = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED']
const stale = error => [409, 412, 428].includes(error?.status)
const denied = error => [401, 403, 404].includes(error?.status)

/** SE-03 · Task Execution & Material Requirements. Requirements document demand only; they never create requests. */
export function TaskExecutionPage({ api, projects, catalog, taskId, user }) {
  const read = useProjectRead(useCallback(signal => api.detail(taskId, signal), [api, taskId]))
  const task = read.data?.task
  const projectId = task?.projectId ?? null
  const projectRead = useProjectRead(useCallback(signal => projectId ? projects.detail(projectId, signal) : Promise.resolve(null), [projects, projectId]))
  const project = projectRead.data?.project
  const [confirm, setConfirm] = useState(false); const [message, setMessage] = useState(null)
  const [today] = useState(utcToday)
  const write = useProjectWrite()
  usePageTrail([{ label: t('Site Tasks'), href: projectId ? `/projects/${projectId}/tasks` : '/projects' }, { label: t('Task Execution Studio') }])

  async function advance() {
    const complete = task.status === 'IN_PROGRESS'
    const result = await write.run(signal => api.advance(taskId, complete, read.data.etag, signal))
    setConfirm(false)
    if (result.ok) { read.replace(result.value); setMessage(complete ? t('Task completed. It and its requirements are now immutable.') : t('Task started.')) }
    else if (stale(result.error)) { setMessage(t('This Task changed. Its latest state has been loaded; review it before trying again.')); refresh() }
    else if (denied(result.error)) read.fail(result.error)
  }
  async function refresh() {
    try { read.replace(await api.detail(taskId)) } catch (error) { if (error.name !== 'AbortError') read.fail(error) }
  }

  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('task')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={read.error} onRetry={read.reload} /></div>
  const activeProject = !project || project.status === 'ACTIVE'
  const operable = task.canOperate && task.status !== 'COMPLETED' && activeProject
  const current = steps.indexOf(task.status)
  return <div className="aw-page">
    <TopbarActions>
      <LinkButton href={`/projects/${projectId}/material-requests`} icon="inventory2">{t('Project Material Requests')}</LinkButton>
      {task.status !== 'COMPLETED' && activeProject && <LinkButton href={`/projects/${projectId}/material-requests/new/${taskId}`} variant="primary" icon="add">{t('Create Material Request for Task')}</LinkButton>}
    </TopbarActions>
    <section className="sw-split-hero" aria-labelledby="task-title">
      <div className="aw-masthead__card">
        <div className="aw-masthead__top"><Eyebrow>{project ? <><bdi>{project.name}</bdi> · {project.status === 'ACTIVE' ? t('Active Project') : t('Completed Project')}</> : t('Task Execution Studio')}</Eyebrow>
          <Pill tone={task.status === 'COMPLETED' ? 'success' : task.status === 'IN_PROGRESS' ? 'accent' : 'neutral'}>{t(taskStatuses[task.status])}</Pill></div>
        <h1 id="task-title" tabIndex={-1}><bdi>{task.title}</bdi></h1>
        <div className="sw-meta-line">
          <span className="aw-person"><Avatar name={task.assigneeName ?? ''} tone={isMine(task, user.id) ? 'manager' : 'soft'} size="sm" />
            <span>{task.assigneeName ? <>{t('Assigned to')} <strong><bdi>{task.assigneeName}</bdi></strong>{isMine(task, user.id) ? ` (${t('You')})` : ''}</> : t('Unassigned')}</span></span>
          <span className={`aw-mono ${isOverdue(task, today) ? 'aw-text-error' : 'aw-muted'}`}>{t('Due')} <Day value={task.dueDate} fallback="No due date" />{isOverdue(task, today) ? ` · ${t('Overdue')}` : ''}</span>
        </div>
        <ol className="sw-lifecycle" aria-label={t('Task lifecycle')}>{steps.map((step, index) => <li key={step} aria-current={index === current ? 'step' : undefined}
          className={index < current ? 'is-done' : index === current ? 'is-current' : ''}>
          <span className="sw-lifecycle__dot" aria-hidden="true">{index < current ? <Symbol name="checkCircle" size={16} /> : index + 1}</span><span>{t(taskStatuses[step])}</span></li>)}</ol>
        {message && <Notice tone={stale(write.error) ? 'warning' : 'success'}>{message}</Notice>}
        {write.error && !stale(write.error) && <Notice tone="error">{t(write.error.message)}</Notice>}
        {task.status === 'COMPLETED' ? <Notice tone="success">{t('Completed tasks are immutable.')}</Notice>
          : !activeProject ? <Notice>{t('This Project is completed. Its tasks are read-only.')}</Notice>
          : !task.canOperate ? <Notice>{t('Only the assigned Site Engineer can operate this Task. You have read-only access.')}</Notice>
          : !task.assignedToUserId ? <Notice tone="warning">{t('A Manager must assign a Site Engineer before this task can start.')}</Notice>
          : <div className="aw-actions"><button type="button" className={`aw-btn ${task.status === 'IN_PROGRESS' ? 'aw-btn--success' : 'aw-btn--primary'}`}
            disabled={write.pending} onClick={() => { write.clear(); setMessage(null); setConfirm(true) }}>
            <Symbol name={task.status === 'IN_PROGRESS' ? 'taskAlt' : 'arrowForward'} size={18} /><span>{task.status === 'IN_PROGRESS' ? t('Complete Task') : t('Start Task')}</span></button></div>}
      </div>
      <figure className="sw-media-card">
        <SiteVisual visual={{ set: 'photo', name: 'roleSiteEngineer' }} priority sizes="(max-width: 1100px) 100vw, 33vw" icon="assignment" />
        <figcaption><IllustrativeTag /><span className="sw-on-dark aw-small">{t('Engineering drawings and the catalog define each requirement; quantities are tracked in catalog units.')}</span></figcaption>
      </figure>
    </section>
    <Requirements api={api} catalog={catalog} task={task} operable={operable} projectId={projectId} />
    {confirm && <Dialog title={task.status === 'IN_PROGRESS' ? t('Complete Task') : t('Start Task')} busy={write.pending} tone={task.status === 'IN_PROGRESS' ? 'success' : 'neutral'}
      onCancel={() => setConfirm(false)} actions={<>
        <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setConfirm(false)} disabled={write.pending}>{t('Cancel')}</button>
        <button type="button" className={`aw-btn ${task.status === 'IN_PROGRESS' ? 'aw-btn--success' : 'aw-btn--primary'}`} onClick={advance} disabled={write.pending}>
          {write.pending ? t('Saving…') : task.status === 'IN_PROGRESS' ? t('Complete') : t('Start')}</button></>}>
      <p><strong><bdi>{task.title}</bdi></strong></p>
      <p>{task.status === 'IN_PROGRESS' ? t('Completion freezes the Task and its requirements.') : t('Start work on this Task.')}</p>
    </Dialog>}
  </div>
}

function Requirements({ api, catalog, task, operable, projectId }) {
  const [page, setPage] = useState(1); const [version, setVersion] = useState(0)
  const [picking, setPicking] = useState(false); const [editing, setEditing] = useState(null)
  const read = useProjectRead(useCallback(signal => api.requirements(task.taskId, page, signal), [api, task.taskId, page]), null, undefined, version)
  const rows = read.data?.data ?? []
  return <section className="sw-requirements" aria-labelledby="req-title">
    <header className="sw-section-head">
      <div><h2 id="req-title">{t('Planned Material Requirements')}</h2>
        <p className="aw-small aw-muted">{t('Engineering bill of materials linked to this task. Material identity and unit are locked to the approved Material Catalog.')}</p></div>
      {operable && <button type="button" className="aw-btn aw-btn--primary" onClick={() => setPicking(true)}><Symbol name="add" size={18} /><span>{t('Add Material Requirement')}</span></button>}
    </header>
    <Notice>{t('Task Material Requirements document engineering demand only. Adding or updating a requirement does not create, approve or purchase a Material Request.')}</Notice>
    {read.status === 'loading' && <Loading label={t('material requirements')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && (rows.length ? <ul className="aw-gallery aw-gallery--3" aria-label={t('Material requirements')}>{rows.map(line =>
      <li key={line.taskMaterialRequirementId} className="aw-card sw-material-card">
        <MaterialVisual name={line.materialName} className="sw-material-card__media" sizes="(max-width: 820px) 100vw, 30vw" />
        <div className="sw-material-card__body">
          <h3><bdi>{line.materialName}</bdi></h3>
          <p className="sw-qty"><span className="aw-mono">{line.requiredQuantity}</span> <span className="aw-muted">{line.unit}</span></p>
          <p className="aw-small aw-muted"><Symbol name="lock" size={14} /> {t('Catalog-locked unit')}</p>
        </div>
        <div className="aw-card__foot sw-material-card__foot">
          {operable ? <button type="button" className="aw-text-btn" onClick={() => setEditing(line)} aria-label={t('Change quantity of {name}', { name: line.materialName })}>{t('Edit Quantity')}</button>
            : <Pill tone="outline">{task.status === 'COMPLETED' ? t('Task Completed (Immutable)') : t('Read-only')}</Pill>}
        </div>
      </li>)}</ul>
      : <Empty title={t('No material requirements linked yet.')} message={operable ? t('Add the catalog materials this task needs.') : undefined} icon="inventory2" />)}
    {read.data && <Pager page={read.data.page} onPage={setPage} label={t('Requirements pagination')} />}
    {task.status !== 'COMPLETED' && <LinkButton href={`/projects/${projectId}/material-requests/new/${task.taskId}`} icon="add">{t('Create Material Request for this Task')}</LinkButton>}
    {picking && <CatalogPicker api={api} catalog={catalog} task={task} existing={rows} onClose={() => setPicking(false)} onAdded={() => { setPicking(false); setVersion(value => value + 1) }} />}
    {editing && <QuantityDialog api={api} line={rows.find(row => row.taskMaterialRequirementId === editing.taskMaterialRequirementId) ?? editing}
      onClose={() => setEditing(null)} onStale={() => setVersion(value => value + 1)} onSaved={() => { setEditing(null); setVersion(value => value + 1) }} />}
  </section>
}

function CatalogPicker({ api, catalog, task, existing, onClose, onAdded }) {
  const id = useId(); const write = useProjectWrite()
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState('')
  const [material, setMaterial] = useState(null); const [quantity, setQuantity] = useState(''); const [error, setError] = useState(null)
  const options = useProjectRead(useCallback(signal => catalog.materials(search, signal), [catalog, search]))
  const taken = new Set(existing.map(row => row.materialId))
  async function add(event) {
    event.preventDefault(); if (write.pending) return
    const invalid = !material ? 'Select a Material.' : quantityError(quantity.trim()); setError(invalid); if (invalid) return
    const result = await write.run(signal => api.addRequirement(task.taskId, { materialId: material.materialId, requiredQuantity: quantity.trim() }, signal))
    if (result.ok) onAdded()
  }
  return <Drawer kicker={t('Approved material catalog (read-only)')} title={t('Add Catalog Material')} onClose={onClose} busy={write.pending} wide
    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={write.pending}>{t('Cancel')}</button>
      <button type="submit" form={id} className="aw-btn aw-btn--primary" disabled={write.pending || !material}>{write.pending ? t('Saving…') : t('Add Requirement')}</button></>}>
    <form className="aw-search aw-search--block" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()) }}>
      <label htmlFor={id + '-search'} className="sr-only">{t('Find a Catalog Material')}</label><Symbol name="search" size={18} />
      <input id={id + '-search'} type="search" value={draft} maxLength={200} placeholder={t('Search the catalog…')} onChange={event => setDraft(event.target.value)} />
      <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
    </form>
    {options.status === 'loading' && <Loading label={t('materials')} />}
    {options.status === 'error' && <Failure error={options.error} onRetry={options.reload} />}
    {options.status === 'ready' && (options.data.length ? <ul className="sw-picker" aria-label={t('Catalog materials')}>{options.data.map(row => {
      const used = taken.has(row.materialId)
      return <li key={row.materialId}><button type="button" className="sw-picker__option" aria-pressed={material?.materialId === row.materialId} disabled={used || write.pending}
        onClick={() => { setMaterial(row); setError(null) }}>
        <MaterialVisual category={row.materialCategoryName} name={row.name} className="sw-picker__thumb" sizes="96px" />
        <span className="aw-grow"><span className="aw-strong aw-block"><bdi>{row.name}</bdi></span><span className="aw-small aw-muted aw-block">{row.materialCategoryName} · {row.defaultUnit}</span></span>
        {used ? <Pill tone="outline">{t('Already required')}</Pill> : material?.materialId === row.materialId ? <Symbol name="checkCircle" size={18} /> : null}
      </button></li>
    })}</ul> : <Empty title={t('No materials found')} icon="inventory2" />)}
    <form id={id} className="aw-form" onSubmit={add} noValidate>
      <div className="aw-field"><label htmlFor={id + '-qty'}>{t('Required quantity')}{material ? ` (${material.defaultUnit})` : ''}</label>
        <input id={id + '-qty'} inputMode="decimal" value={quantity} aria-invalid={Boolean(error)} aria-describedby={id + '-hint'} onChange={event => { setQuantity(event.target.value); setError(null) }} />
        <p className="aw-hint" id={id + '-hint'}>{t('Positive decimal quantity with up to 3 decimal places. The catalog unit becomes fixed when saved.')}</p></div>
      {error && <p className="aw-field-error" role="alert">{t(error)}</p>}
      {write.error && <Notice tone="error">{t(write.error.message)}</Notice>}
    </form>
  </Drawer>
}

function QuantityDialog({ api, line, onClose, onSaved, onStale }) {
  const id = useId(); const write = useProjectWrite()
  const [quantity, setQuantity] = useState(line.requiredQuantity); const [error, setError] = useState(null)
  async function save(event) {
    event?.preventDefault(); if (write.pending) return
    const invalid = quantityError(quantity.trim()); setError(invalid); if (invalid) return
    const result = await write.run(signal => api.editRequirement(line.taskMaterialRequirementId, quantity.trim(), line.etag, signal))
    if (result.ok) onSaved()
    else if (stale(result.error)) onStale()
  }
  return <Dialog title={t('Change Required Quantity')} busy={write.pending} onCancel={onClose} actions={<>
    <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={write.pending}>{t('Cancel')}</button>
    <button type="submit" form={id} className="aw-btn aw-btn--primary" disabled={write.pending}>{write.pending ? t('Saving…') : t('Save Quantity')}</button></>}>
    <p><span className="aw-label">{t('Material (locked)')}</span><br /><strong><bdi>{line.materialName}</bdi></strong></p>
    <form id={id} className="aw-form" onSubmit={save} noValidate>
      <div className="aw-field"><label htmlFor={id + '-qty'}>{t('New required quantity ({unit})', { unit: line.unit })}</label>
        <input id={id + '-qty'} inputMode="decimal" value={quantity} aria-invalid={Boolean(error)} onChange={event => { setQuantity(event.target.value); setError(null) }} /></div>
      {error && <p className="aw-field-error" role="alert">{t(error)}</p>}
      {stale(write.error) && <Notice tone="warning">{t('This requirement changed. The latest version has been loaded and your value is kept; review it and save again.')}</Notice>}
      {write.error && !stale(write.error) && <Notice tone="error">{t(write.error.message)}</Notice>}
    </form>
  </Dialog>
}
