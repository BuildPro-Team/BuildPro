import { useCallback, useId, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { useMaterialRequestProject } from '../material-requests/useMaterialRequestProject.js'
import { decisionCommentError, normalizeSpecification, specificationLimit, statusLabel } from '../material-requests/materialRequestValidation.js'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Day, Dialog, Empty, Failure, Instant, LinkButton, Loading, Notice, Pager, Pill, RequestStatus, ShortId } from './ManagerKit.jsx'

const actions = {
  approve: { label: 'Approve Request', title: 'Approve Material Request', tone: 'success', required: false },
  reject: { label: 'Reject', title: 'Reject Material Request', tone: 'danger', required: true },
  'request-modification': { label: 'Request Modification', title: 'Request Modification', tone: 'warning', required: true },
}
const stale = error => [409, 412, 428].includes(error?.status)
const denied = error => [401, 403, 404].includes(error?.status)

/** ARCH-04 · Executive Decision Studio (Approval Center) for one Project's pending Material Requests. */
export function DecisionStudioPage({ api, tasks, projects, projectId, requestId, user }) {
  const [page, setPage] = useState(1); const [queueVersion, setQueueVersion] = useState(0)
  const projectAccess = useMaterialRequestProject(projects, projectId)
  const queue = useProjectRead(useCallback(signal => api.list(projectId, { status: 'PENDING_APPROVAL', page, pageSize: 25 }, signal), [api, projectId, page]), null, undefined, queueVersion)
  const project = projectAccess.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Executive Decision Studio') }])
  const rows = queue.data?.data ?? []
  const selected = requestId ?? rows[0]?.materialRequestId ?? null
  const select = id => navigate(`/projects/${projectId}/approvals/${id}`)

  return <div className="aw-page">
    <TopbarActions><span className="aw-role-chip">{t('Manager · Decision Authority')}</span>
      <LinkButton href={`/projects/${projectId}/material-requests`} icon="inventory2">{t('Demand Gallery')}</LinkButton></TopbarActions>
    {!selected && projectAccess.status === 'error' && <Failure error={projectAccess.error} onRetry={projectAccess.reload} />}
    <div className="aw-studio">
      <section className="aw-queue" aria-labelledby="queue-title">
        <header className="aw-queue__head">
          <div><p className="aw-label">{t('Active Project Queue')}</p><h1 id="queue-title" tabIndex={-1}>{t('Approval Center')}</h1></div>
          <Pill tone="warning">{t('{count} Awaiting', { count: formatNumber(queue.data?.page.totalItems ?? 0) })}</Pill>
        </header>
        {queue.status === 'loading' && <Loading label={t('pending requests')} />}
        {queue.status === 'error' && <Failure error={queue.error} onRetry={queue.reload} />}
        {queue.status === 'ready' && (rows.length ? <ul className="aw-queue__list" aria-label={t('Pending decisions')}>{rows.map(row => {
          const active = row.materialRequestId === selected
          return <li key={row.materialRequestId}><button type="button" className="aw-queue__item" aria-current={active ? 'true' : undefined} onClick={() => select(row.materialRequestId)}>
            <span className="aw-queue__line"><ShortId value={row.materialRequestId} /><RequestStatus status={row.status} /></span>
            <span className="aw-person"><Avatar name={row.requestedByName} size="sm" /><span><span className="aw-strong"><bdi>{row.requestedByName}</bdi></span>
              <span className="aw-mono aw-muted aw-block">{t('Required')} <Day value={row.requiredDate} fallback="Not set" /></span></span></span>
          </button></li>
        })}</ul> : <Empty title={t('No requests awaiting a decision')} message={t('Submitted requests for this Project will appear here.')} icon="taskAlt" />)}
        {queue.data && <Pager page={queue.data.page} onPage={setPage} label={t('Approval queue pagination')} />}
      </section>
      {selected
        ? <DecisionDocument key={selected} api={api} tasks={tasks} requestId={selected} projectId={projectId} projectAccess={projectAccess} user={user} onDecided={() => setQueueVersion(value => value + 1)} />
        : <section className="aw-document aw-document--empty"><Empty title={t('Select a request')} message={t('Choose a pending request from the queue to open its decision brief.')} icon="assignment" /></section>}
    </div>
  </div>
}

function DecisionDocument({ api, tasks, requestId, projectId, projectAccess, user, onDecided }) {
  const read = useProjectRead(useCallback(signal => api.detail(requestId, signal), [api, requestId]))
  const [historyVersion, setHistoryVersion] = useState(0)
  const history = useProjectRead(useCallback(signal => api.history(requestId, { page: 1, pageSize: 25 }, signal), [api, requestId]), null, undefined, historyVersion)
  const request = read.data?.request
  const linkedTaskId = request?.taskId ?? null
  const taskRead = useProjectRead(useCallback(signal => linkedTaskId ? tasks.detail(linkedTaskId, signal).then(value => value.task) : Promise.resolve(null), [tasks, linkedTaskId]))
  const write = useProjectWrite()
  const [action, setAction] = useState(null); const [comment, setComment] = useState(''); const [invalid, setInvalid] = useState(null)
  const [conflict, setConflict] = useState(false); const [recorded, setRecorded] = useState(null)
  const commentId = useId()

  if (read.status === 'loading') return <section className="aw-document"><Loading label={t('decision brief')} /></section>
  if (read.status === 'error') return <section className="aw-document"><Failure error={read.error} onRetry={read.reload} /></section>

  const self = request.requestedByUserId === user.id?.toLowerCase()
  const project = projectAccess.data?.project
  const matchesProject = request.projectId === projectId
  const pending = request.status === 'PENDING_APPROVAL'
  const blocked = self || !matchesProject || !projectAccess.active || !pending || conflict
  const projectFeedback = pending && !self && matchesProject && <>
    {projectAccess.completed && <Notice tone="warning">{t('The Project is completed. Decisions are unavailable.')}</Notice>}
    {projectAccess.status === 'loading' && <Loading label={t('Project')} />}
    {projectAccess.status === 'error' && <Failure error={projectAccess.error} onRetry={projectAccess.reload} />}
  </>

  async function reload() {
    try { read.replace(await api.detail(requestId)); setConflict(false); write.clear() }
    catch (failure) { if (failure.name !== 'AbortError') read.fail(failure) }
  }
  async function confirm() {
    if (write.pending || blocked) return
    const error = decisionCommentError(comment, action); setInvalid(error); if (error) return
    const etag = read.data.etag
    const result = await write.run(async signal => await projectAccess.check(signal)
      ? api.decide(requestId, action, normalizeSpecification(comment), etag, signal) : null)
    if (result.value) {
      read.replace(result.value); setRecorded(result.value.request.status); setAction(null); setComment('')
      setHistoryVersion(value => value + 1); onDecided()
    } else if (stale(result.error)) {
      if (result.error.code === 'MATERIAL_REQUEST_INVALID_TRANSITION') projectAccess.reload()
      setAction(null); setConflict(true)
    }
    else if (denied(result.error)) { setAction(null); read.fail(result.error) }
    else if (result.error?.status === 422) setInvalid('Enter a valid decision comment.')
  }

  return <section className="aw-document" aria-labelledby="brief-title">
    {conflict && !projectAccess.completed && <div className="aw-conflict" role="alert">
      <Symbol name="warning" size={22} />
      <div><p className="aw-strong">{t('Stale-version conflict')}</p>
        <p>{t('This Material Request was updated by another authorized actor since you opened it. Reload the latest state before deciding. Your comment is kept.')}</p></div>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={reload}><Symbol name="refresh" size={16} /><span>{t('Reload Latest')}</span></button>
    </div>}
    <header className="aw-brief">
      <Avatar name={request.requestedByName} tone="manager" size="xl" />
      <div className="aw-brief__text">
        <p className="aw-brief__kicker"><span>{t('Decision Brief')} · <ShortId value={requestId} /></span><RequestStatus status={request.status} /></p>
        <h2 id="brief-title">{t('Requested by {name}', { name: request.requestedByName })}</h2>
      </div>
      <div className="aw-brief__date"><p className="aw-label">{t('Required on site')}</p><p className="aw-mono aw-figure-sm"><Day value={request.requiredDate} fallback="Not set" /></p></div>
    </header>
    <dl className="aw-facts aw-facts--3">
      <div className="aw-kv"><dt>{t('Project')}</dt><dd>{project ? <bdi>{project.name}</bdi> : '—'}</dd></div>
      <div className="aw-kv"><dt>{t('Linked Task')}</dt><dd>{request.taskId ? (taskRead.data ? <bdi>{taskRead.data.title}</bdi> : taskRead.status === 'error' ? t('Linked Task unavailable') : <ShortId value={request.taskId} />) : t('No linked task')}</dd></div>
      <div className="aw-kv"><dt>{t('Created')}</dt><dd className="aw-mono"><Instant value={request.createdAt} /></dd></div>
    </dl>
    <h3 className="aw-section-title">{t('Requested Materials')}</h3>
    {request.items.length ? <ul className="aw-ledger">{request.items.map(item => <li key={item.materialRequestItemId}>
      <div><p className="aw-strong"><bdi>{item.materialName}</bdi></p><p className="aw-muted aw-small">{item.specification ? <bdi>{item.specification}</bdi> : t('No specifications')}</p></div>
      <p className="aw-ledger__qty"><span className="aw-mono">{item.requestedQuantity}</span> <span className="aw-muted">{item.unit}</span></p>
    </li>)}</ul> : <p className="aw-muted">{t('This request has no items.')}</p>}

    <h3 className="aw-section-title">{t('Decision History')}</h3>
    {history.status === 'loading' && <Loading label={t('decision history')} />}
    {history.status === 'error' && <Failure error={history.error} onRetry={history.reload} />}
    {history.status === 'ready' && (history.data.data.length ? <ol className="aw-history">{history.data.data.map(row => <li key={row.materialRequestDecisionId}>
      <p className="aw-history__line"><RequestStatus status={row.decision} /><span className="aw-mono aw-muted"><Instant value={row.decidedAt} /></span></p>
      <p className="aw-mono aw-muted aw-small">{t('Decided by')} <ShortId value={row.decidedByUserId} />{row.decidedByUserId === user.id?.toLowerCase() ? ` · ${t('You')}` : ''}</p>
      <p>{row.comments ? <bdi>{row.comments}</bdi> : <span className="aw-muted">{t('No comment recorded.')}</span>}</p>
    </li>)}</ol> : <p className="aw-muted aw-dashed">{t('No Manager decisions recorded yet for this request.')}</p>)}

    <footer className="aw-decision">
      <p className="aw-muted aw-small">{t('Self-decisions and direct item edits are prohibited. The server re-checks every decision.')}</p>
      {recorded && <Notice tone="success">{t('Decision recorded: {status}.', { status: t(statusLabel(recorded)) })}</Notice>}
      {self && pending && <Notice tone="warning">{t('You submitted this request, so another Manager must decide it.')}</Notice>}
      {!action && projectFeedback}
      {!matchesProject && pending && <Notice tone="warning">{t('Material Request unavailable')}</Notice>}
      {!pending ? <Pill tone={recorded ? 'success' : 'neutral'}>{t('Current status: {status}', { status: t(statusLabel(request.status)) })}</Pill>
        : <div className="aw-decision__actions">
          {['reject', 'request-modification', 'approve'].map(key => <button key={key} type="button" disabled={blocked || write.pending}
            className={`aw-btn aw-btn--${key === 'approve' ? 'primary' : key === 'reject' ? 'danger-outline' : 'warning'}`}
            onClick={() => { write.clear(); setInvalid(null); setAction(key) }}>{t(actions[key].label)}</button>)}
        </div>}
    </footer>

    {action && <Dialog title={t(actions[action].title)} busy={write.pending} tone={actions[action].tone} onCancel={() => setAction(null)} actions={<>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setAction(null)} disabled={write.pending}>{t('Cancel')}</button>
      <button type="button" className={`aw-btn aw-btn--${action === 'reject' ? 'danger' : 'primary'}`} onClick={confirm} disabled={write.pending || blocked}>{write.pending ? t('Submitting…') : t('Confirm Decision')}</button></>}>
      <p>{actions[action].required ? t('A nonblank comment is required for this decision.') : t('An approval comment is optional.')}</p>
      <div className="aw-field">
        <label htmlFor={commentId}>{actions[action].required ? t('Decision comment (required)') : t('Decision comment (optional)')}</label>
        <textarea id={commentId} rows={4} value={comment} maxLength={specificationLimit} disabled={write.pending || blocked}
          aria-invalid={Boolean(invalid)} aria-describedby={`${commentId}-hint${invalid ? ` ${commentId}-error` : ''}`}
          onChange={event => { setComment(event.target.value); setInvalid(null) }} />
        <p className="aw-hint" id={`${commentId}-hint`}>{t('Use up to 2,000 characters.')}</p>
        {invalid && <p className="aw-field-error" id={`${commentId}-error`} role="alert">{t(invalid)}</p>}
      </div>
      {projectFeedback}
      {write.error && !stale(write.error) && write.error.status !== 422 && <Notice tone="error">{t(write.error.message)}</Notice>}
    </Dialog>}
  </section>
}
