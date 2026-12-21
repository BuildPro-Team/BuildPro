import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { quantityError, requiredDateError, specificationError, specificationLimit } from '../material-requests/materialRequestValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Dialog, Empty, Eyebrow, Failure, LinkButton, Loading, Notice, Pill, RequestStatus } from '../manager-workspace/ManagerKit.jsx'
import { builderPlan, duplicateMaterials, editableStatuses, isOwner, rebaseRequestDraft, requestDraftLine } from './siteModel.js'
import { MaterialVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const stale = error => [409, 412, 428].includes(error?.status)
const denied = error => [401, 403, 404].includes(error?.status)
let lineSerial = 0
const fromRequest = request => ({
  requiredDate: request.requiredDate ?? '', taskId: request.taskId ?? '',
  lines: request.items.map(requestDraftLine),
})

/** Route adapter: loads the existing request (edit) or the Project (new) before showing the builder. */
export function RequestBuilderPage({ api, tasks, projects, projectId, requestId, initialTaskId, user }) {
  const existing = useProjectRead(useCallback(signal => requestId ? api.detail(requestId, signal) : Promise.resolve(null), [api, requestId]))
  const pid = existing.data?.request.projectId ?? projectId
  const projectRead = useProjectRead(useCallback(signal => pid ? projects.detail(pid, signal) : Promise.resolve(null), [projects, pid]))
  if (existing.status === 'loading' || projectRead.status === 'loading') return <div className="aw-page"><Loading label={t('Material Request')} /></div>
  if (existing.status === 'error') return <div className="aw-page"><Failure error={existing.error} onRetry={existing.reload} /></div>
  if (projectRead.status === 'error') return <div className="aw-page"><Failure error={projectRead.error} onRetry={projectRead.reload} /></div>
  const project = projectRead.data.project
  const request = existing.data?.request
  const editable = project.status === 'ACTIVE' && (!request || (isOwner(request, user.id) && editableStatuses.includes(request.status)))
  if (!editable) return <div className="aw-page"><Notice tone="warning" action={request && <LinkButton href={`/material-requests/${request.materialRequestId}`}>{t('View Request')}</LinkButton>}>
    {project.status !== 'ACTIVE' ? t('This Project is completed. New requests and edits are unavailable.') : t('This request is read-only for you. Only its requester can edit it while it is a draft or returned for modification.')}</Notice></div>
  return <Builder api={api} tasks={tasks} projects={projects} project={project} initial={existing.data} initialTaskId={initialTaskId} />
}

function Builder({ api, tasks, projects, project, initial, initialTaskId }) {
  const ids = useId()
  const [saved, setSaved] = useState(initial)
  const [draft, setDraft] = useState(() => initial ? fromRequest(initial.request) : { requiredDate: '', taskId: initialTaskId ?? '', lines: [] })
  const [errors, setErrors] = useState({}); const [notice, setNotice] = useState(null); const [confirm, setConfirm] = useState(false)
  const [draftSearch, setDraftSearch] = useState(''); const [search, setSearch] = useState('')
  const write = useProjectWrite(); const current = useRef(initial)
  useEffect(() => { current.current = saved }, [saved])
  const projectId = project.projectId
  const loadProject = useCallback(signal => projects.detail(projectId, signal), [projects, projectId])
  const projectAccess = useProjectRead(loadProject, { project })
  const projectStatus = projectAccess.data?.project.status
  const writeDisabled = write.pending || projectStatus !== 'ACTIVE'
  const status = saved?.request.status ?? null
  const taskLocked = Boolean(saved) && status !== 'DRAFT'
  usePageTrail([{ label: t('Material Requests'), href: `/projects/${projectId}/material-requests` }, { label: t('Material Request Builder') }])

  const catalog = useProjectRead(useCallback(signal => api.materials(search, signal), [api, search]))
  const taskOptions = useProjectRead(useCallback(async signal => {
    const rows = []; let page = 1; let result
    do { result = await tasks.list(projectId, { page, pageSize: 100 }, signal); rows.push(...result.data); page += 1 } while (page <= result.page.totalPages && page <= 5)
    return rows
  }, [tasks, projectId]))
  const selectableTasks = (taskOptions.data ?? []).filter(task => task.status !== 'COMPLETED' || task.taskId === draft.taskId)
  const plan = useMemo(() => builderPlan(saved?.request, draft), [saved, draft])
  const dirty = !saved || plan.length > 0
  const chosen = new Set(draft.lines.map(line => line.materialId))

  const update = (key, change) => { setDraft(value => ({ ...value, lines: value.lines.map(line => line.key === key ? { ...line, ...change } : line) })); setNotice(null) }
  const addMaterial = material => {
    if (chosen.has(material.materialId)) return
    setDraft(value => ({ ...value, lines: [...value.lines, { key: 'new-' + (++lineSerial), itemId: null, materialId: material.materialId, materialName: material.name,
      unit: material.defaultUnit, category: material.materialCategoryName, quantity: '', specification: '' }] })); setNotice(null)
  }
  function validate(forSubmit) {
    const next = {}
    const dateError = requiredDateError(draft.requiredDate); if (dateError) next.date = dateError
    for (const line of draft.lines) {
      const problem = quantityError(line.quantity.trim()) || specificationError(line.specification)
      if (problem) next[line.key] = problem
    }
    if (duplicateMaterials(draft.lines).length) next.general = 'Each material may appear once per request.'
    if (forSubmit && !draft.lines.length) next.general = 'Add at least one item before submitting.'
    setErrors(next)
    return Object.keys(next).length === 0
  }
  // The Project read checks current lifecycle status. Writes still use the Material Request revision.
  async function checkProject(signal) {
    try {
      const latest = await loadProject(signal)
      if (signal.aborted) return false
      projectAccess.replace(latest)
      return latest.project.status === 'ACTIVE'
    } catch (error) {
      if (!signal.aborted && error.name !== 'AbortError') projectAccess.fail(error)
      return false
    }
  }

  // Persists the local draft step by step with the latest ETag; partial progress stays saved and visible on failure.
  async function persist(signal) {
    let state = current.current
    if (!state) {
      state = await api.create(projectId, draft.requiredDate, signal, draft.taskId || undefined)
      current.current = state; setSaved(state)
    }
    for (const step of builderPlan(state.request, draft)) {
      const { request, etag } = state; const id = request.materialRequestId
      if (step.kind === 'remove') state = await api.removeItem(id, step.item.materialRequestItemId, etag, signal)
      else if (step.kind === 'change') state = await api.changeItem(id, step.line.itemId, step.changes, etag, signal)
      else if (step.kind === 'add') {
        state = await api.addItem(id, { materialId: step.line.materialId, requestedQuantity: step.line.quantity.trim(), specification: step.line.specification.trim() || null }, etag, signal)
        const item = state.request.items.find(entry => entry.materialId === step.line.materialId)
        if (item) setDraft(value => ({ ...value, lines: value.lines.map(line => line.key === step.line.key ? { ...line, itemId: item.materialRequestItemId } : line) }))
      } else if (step.kind === 'date') state = await api.updateRequiredDate(id, draft.requiredDate, etag, signal)
      else if (step.kind === 'task') state = await api.updateTask(id, draft.taskId, etag, signal)
      current.current = state; setSaved(state)
    }
    return state
  }
  async function recover(error) {
    if (error.code === 'MATERIAL_REQUEST_INVALID_TRANSITION') projectAccess.reload()
    if (denied(error) && error.status !== 403) return
    if (stale(error) && current.current) {
      const previous = current.current
      try {
        const latest = await api.detail(previous.request.materialRequestId)
        if (current.current !== previous) return
        current.current = latest
        setSaved(latest)
        setDraft(value => rebaseRequestDraft(previous.request, latest.request, value))
        setNotice({ tone: 'warning', text: t('The request changed on the server. The latest saved version is loaded and your unsaved edits are kept; review them and save again.') })
      } catch { setNotice({ tone: 'error', text: t(error.message) }) }
    }
  }
  async function saveDraft() {
    if (writeDisabled || !validate(false)) return
    const result = await write.run(async signal => await checkProject(signal) ? persist(signal) : null)
    if (result.value) setNotice({ tone: 'success', text: t('Draft saved.') })
    else if (result.error) await recover(result.error)
  }
  async function submit() {
    if (writeDisabled) return
    const result = await write.run(async signal => {
      if (!await checkProject(signal)) return null
      const state = await persist(signal)
      return api.submit(state.request.materialRequestId, state.etag, signal)
    })
    setConfirm(false)
    if (result.value) navigate(`/material-requests/${result.value.request.materialRequestId}`, { state: { notice: 'submitted' } })
    else if (result.error) await recover(result.error)
  }
  const visibleError = write.error && !stale(write.error) ? write.error : null
  const lineCount = draft.lines.length

  if (status && !editableStatuses.includes(status)) return <div className="aw-page"><Notice tone="warning"
    action={<LinkButton href={`/material-requests/${saved.request.materialRequestId}`}>{t('View Request')}</LinkButton>}>
    {t('This request is read-only for you. Only its requester can edit it while it is a draft or returned for modification.')}
  </Notice></div>

  return <div className="aw-page">
    <TopbarActions>
      {saved && !dirty ? <Pill tone="success">{t('Draft saved')}</Pill> : <Pill tone="warning">{saved ? t('Unsaved changes') : t('Not saved yet')}</Pill>}
      <LinkButton href={`/projects/${projectId}/material-requests`} icon="arrowBack">{t('Material Requests')}</LinkButton>
    </TopbarActions>
    <section className="aw-banner aw-banner--plain" aria-labelledby="builder-title">
      <div className="aw-banner__text"><Eyebrow>{t('Architectural Material Planning Atelier')}</Eyebrow>
        <div className="aw-meta-row"><h1 id="builder-title" tabIndex={-1}>{t('Material Request Builder')}</h1>{status && <RequestStatus status={status} />}</div>
        <p className="aw-lede">{t('Select approved materials for {project}, specify quantities and technical notes, and submit for Manager approval.', { project: project.name })}</p></div>
      <div className="aw-banner__tools sw-builder-head">
        <div className="aw-field"><label htmlFor={ids + '-date'}>{t('Required on-site date (optional)')}</label>
          <input id={ids + '-date'} type="date" value={draft.requiredDate} disabled={writeDisabled} aria-invalid={Boolean(errors.date)}
            onChange={event => { setDraft(value => ({ ...value, requiredDate: event.target.value })); setErrors(value => ({ ...value, date: null })) }} />
          {errors.date && <p className="aw-field-error">{t(errors.date)}</p>}</div>
        <div className="aw-field"><label htmlFor={ids + '-task'}>{taskLocked ? t('Linked Task (locked after first submission)') : t('Linked Task (optional)')}</label>
          <select id={ids + '-task'} value={draft.taskId} disabled={taskLocked || writeDisabled || taskOptions.status !== 'ready'} onChange={event => setDraft(value => ({ ...value, taskId: event.target.value }))}>
            <option value="">{t('No linked task')}</option>
            {draft.taskId && !selectableTasks.some(task => task.taskId === draft.taskId) && <option value={draft.taskId}>{t('Selected Task')}</option>}
            {selectableTasks.map(task => <option key={task.taskId} value={task.taskId}>{task.title}</option>)}
          </select>
          {write.error?.fields?.includes('taskId') && <p className="aw-field-error">{t('Choose a Task from this Project.')}</p>}</div>
      </div>
    </section>
    {projectStatus === 'COMPLETED' && <Notice tone="warning">{t('This Project is completed. New requests and edits are unavailable.')}</Notice>}
    {projectAccess.status === 'loading' && <Loading label={t('Project')} />}
    {projectAccess.status === 'error' && <Failure error={projectAccess.error} onRetry={projectAccess.reload} />}
    <div className="sw-builder">
      <section className="aw-card aw-card--pad" aria-labelledby="catalog-title">
        <header className="aw-card__header"><h2 id="catalog-title">{t('Approved Material Catalog')}</h2></header>
        <form className="aw-search aw-search--block" role="search" onSubmit={event => { event.preventDefault(); setSearch(draftSearch.trim()) }}>
          <label htmlFor={ids + '-search'} className="sr-only">{t('Filter catalog materials')}</label><Symbol name="search" size={18} />
          <input id={ids + '-search'} type="search" value={draftSearch} maxLength={200} placeholder={t('Filter catalog materials…')} onChange={event => setDraftSearch(event.target.value)} />
          <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
        </form>
        {catalog.status === 'loading' && <Loading label={t('materials')} />}
        {catalog.status === 'error' && <Failure error={catalog.error} onRetry={catalog.reload} />}
        {catalog.status === 'ready' && (catalog.data.length ? <ul className="sw-catalog" aria-label={t('Catalog materials')}>{catalog.data.map(row => {
          const added = chosen.has(row.materialId)
          return <li key={row.materialId} className="sw-catalog__item">
            <MaterialVisual category={row.materialCategoryName} name={row.name} className="sw-catalog__media" sizes="(max-width: 820px) 50vw, 220px" />
            <div className="sw-catalog__body"><span className="aw-small aw-muted">{row.materialCategoryName}</span><span className="aw-strong"><bdi>{row.name}</bdi></span><span className="aw-mono aw-small">{row.defaultUnit}</span></div>
            <button type="button" className={`aw-btn aw-btn--small ${added ? 'aw-btn--ghost' : 'aw-btn--secondary'}`} disabled={added || writeDisabled} onClick={() => addMaterial(row)}
              aria-label={added ? t('{name} is already in the request', { name: row.name }) : t('Add {name}', { name: row.name })}>
              <Symbol name={added ? 'checkCircle' : 'add'} size={16} /><span>{added ? t('Added to request') : t('Add Material')}</span></button>
          </li>
        })}</ul> : <Empty title={t('No materials found')} icon="inventory2" />)}
      </section>
      <section className="aw-card aw-card--pad sw-schedule" aria-labelledby="lines-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Request schedule')}</p><h2 id="lines-title">{t('Selected Material Lines')}</h2></div>
          <Pill tone="neutral">{t('{count} items', { count: formatNumber(lineCount) })}</Pill></header>
        <p className="aw-small aw-muted">{t('Each material may appear once per request. The linked task becomes locked after first submission.')}</p>
        {lineCount ? <ol className="sw-lines">{draft.lines.map(line => <li key={line.key} className={`sw-line${errors[line.key] ? ' sw-line--invalid' : ''}`}>
          <div className="sw-line__head"><MaterialVisual category={line.category} name={line.materialName} className="sw-line__thumb" sizes="64px" />
            <div className="aw-grow"><p className="aw-strong"><bdi>{line.materialName}</bdi></p><p className="aw-small aw-muted">{line.itemId ? t('Saved line') : t('New line · not saved yet')}</p></div>
            <button type="button" className="aw-icon-btn" disabled={writeDisabled} onClick={() => { setDraft(value => ({ ...value, lines: value.lines.filter(entry => entry.key !== line.key) })); setNotice(null) }}
              aria-label={t('Remove {name}', { name: line.materialName })}><Symbol name="close" size={16} /></button></div>
          <div className="sw-line__fields">
            <div className="aw-field"><label htmlFor={`${ids}-${line.key}-qty`}>{t('Quantity ({unit})', { unit: line.unit })}</label>
              <input id={`${ids}-${line.key}-qty`} inputMode="decimal" value={line.quantity} disabled={writeDisabled} aria-invalid={Boolean(errors[line.key])}
                onChange={event => { update(line.key, { quantity: event.target.value }); setErrors(value => ({ ...value, [line.key]: null })) }} /></div>
            <div className="aw-field"><label htmlFor={`${ids}-${line.key}-spec`}>{t('Specification (optional)')}</label>
              <textarea id={`${ids}-${line.key}-spec`} rows={2} maxLength={specificationLimit} value={line.specification} disabled={writeDisabled}
                onChange={event => { update(line.key, { specification: event.target.value }); setErrors(value => ({ ...value, [line.key]: null })) }} /></div>
          </div>
          {errors[line.key] && <p className="aw-field-error" role="alert">{t(errors[line.key])}</p>}
        </li>)}</ol> : <Empty title={t('No materials selected yet.')} message={t('Add materials from the approved catalog.')} icon="inventory2" />}
        {errors.general && <Notice tone="error">{t(errors.general)}</Notice>}
        {notice && projectStatus !== 'COMPLETED' && <Notice tone={notice.tone}>{notice.text}</Notice>}
        {visibleError && <Notice tone="error">{t(visibleError.message)}{saved ? ` ${t('Changes saved before the failure are kept; unsaved lines are still shown.')}` : ''}</Notice>}
        <div className="sw-schedule__actions">
          <button type="button" className="aw-btn aw-btn--secondary" disabled={writeDisabled || (!dirty && Boolean(saved))} onClick={saveDraft}>{write.pending ? t('Saving…') : t('Save Draft')}</button>
          <button type="button" className="aw-btn aw-btn--primary" disabled={writeDisabled || !lineCount} onClick={() => { if (validate(true)) { write.clear(); setConfirm(true) } }}>
            {status === 'MODIFICATION_REQUESTED' ? t('Resubmit for Approval') : t('Submit for Approval')}</button>
        </div>
        {saved && <a className="aw-text-link" href={`/material-requests/${saved.request.materialRequestId}`} onClick={followLink}>{t('View request record')}</a>}
      </section>
    </div>
    {confirm && <Dialog title={status === 'MODIFICATION_REQUESTED' ? t('Resubmit for Approval') : t('Submit for Approval')} busy={write.pending} onCancel={() => setConfirm(false)} actions={<>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setConfirm(false)} disabled={write.pending}>{t('Cancel')}</button>
      <button type="button" className="aw-btn aw-btn--primary" onClick={submit} disabled={writeDisabled}>{write.pending ? t('Submitting…') : t('Submit')}</button></>}>
      <p>{t('Unsaved changes are saved first. After submission the request is frozen until a Manager decides, and the linked task can no longer change.')}</p>
      <p className="aw-strong">{t('{count} material lines', { count: formatNumber(lineCount) })}</p>
    </Dialog>}
  </div>
}
