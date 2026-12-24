import { useCallback, useId, useRef, useState } from 'react'
import { ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { decisionCommentError, normalizeSpecification, statusLabel } from './materialRequestValidation.js'
import { localDateFormat, t } from '../../i18n/i18n.js'

const outcomes = [
  ['approve', 'Approve'],
  ['reject', 'Reject'],
  ['request-modification', 'Request modification'],
]
const inaccessible = error => [401, 403, 404].includes(error?.status)
const historyDate = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })

export function MaterialRequestDecisionPanel({ api, requestId, initial, project, onDecisionSaved }) {
  const id = useId()
  const reasonInput = useRef(null)
  const write = useProjectWrite()
  const [action, setAction] = useState('approve')
  const [reason, setReason] = useState('')
  const [invalid, setInvalid] = useState(null)
  const [failedRevision, setFailedRevision] = useState(null)
  const [reviewLatest, setReviewLatest] = useState(false)
  const load = useCallback(signal => api.detail(requestId, signal), [api, requestId])
  const forget = useCallback(error => { if (inaccessible(error)) setReason('') }, [])
  const read = useProjectRead(load, initial, forget)
  const terminal = inaccessible(read.error)
  const pending = read.data?.request.status === 'PENDING_APPROVAL'
  const sameRevision = failedRevision !== null && read.data?.etag === failedRevision
  const request = read.data?.request
  const changed = [409, 412, 428].includes(write.error?.status)

  const disabled = write.pending || !project.active

  async function decide(event) {
    event.preventDefault()
    if (!pending || sameRevision || disabled || terminal) return
    const error = decisionCommentError(reason, action)
    setInvalid(error)
    if (error) { reasonInput.current?.focus(); return }
    const etag = read.data.etag
    const result = await write.run(async signal => await project.check(signal)
      ? api.decide(requestId, action, normalizeSpecification(reason), etag, signal) : null)
    if (result.value) {
      setReason('')
      setReviewLatest(false)
      setFailedRevision(null)
      read.replace(result.value)
      onDecisionSaved?.(result.value)
    } else if (inaccessible(result.error)) {
      setReviewLatest(false)
      read.fail(result.error)
      write.clear()
    } else if (result.error?.status === 422) {
      setInvalid('Enter a valid decision comment.')
      requestAnimationFrame(() => reasonInput.current?.focus())
    } else if (result.error && result.error.code !== 'AUTH_CSRF_INVALID') {
      if (result.error.code === 'MATERIAL_REQUEST_INVALID_TRANSITION') project.reload()
      setFailedRevision([409, 412].includes(result.error.status) ? read.data.etag : null)
      setReviewLatest(true)
      read.reload()
    }
  }

  return <section className="project-panel" aria-labelledby={id}>
    <h2 id={id}>{t("Manager decision")}</h2>
    {terminal ? <ProjectNotice error={read.error} /> : <>
      {read.status === 'loading' && <ProjectLoading label={t("request details")} />}
      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
      {request && <ProjectNotice>{t("Current status")}{' '}{t(statusLabel(request.status))}</ProjectNotice>}
      {pending && (!initial || reviewLatest) && <ul aria-label={t("Request items")}>{request.items.map(item => <li key={item.materialRequestItemId}>
        {item.materialName} · {item.requestedQuantity} {item.unit}
        {item.specification && <p className="mr-decision-comment">{item.specification}</p>}
      </li>)}</ul>}
      {reviewLatest && pending && <ProjectNotice>{sameRevision
        ? t('A newer revision is unavailable. Reload before submitting again.')
        : t('Review the current request and submit again when ready.')}</ProjectNotice>}
      {sameRevision && <button className="auth-secondary" onClick={read.reload}>{t("Reload latest data")}</button>}
      {pending && <form noValidate onSubmit={decide} aria-busy={write.pending}>
        <fieldset disabled={disabled} className="project-field">
          <legend>{t("Decision")}</legend>
          {outcomes.map(([value, label]) => <label key={value}>
            <input type="radio" name={id} value={value} checked={action === value} onChange={() => { setAction(value); setInvalid(null); write.clear() }} /> {t(label)}
          </label>)}
        </fieldset>
        <div className="project-field">
          <label htmlFor={id + '-reason'}>{action === 'approve' ? t('Comment (optional)') : t('Reason')}</label>
          <textarea id={id + '-reason'} ref={reasonInput} value={reason} required={action !== 'approve'}
            aria-invalid={Boolean(invalid)} aria-describedby={id + '-hint' + (invalid ? ' ' + id + '-error' : '')}
            disabled={disabled} onChange={event => { setReason(event.target.value); setInvalid(null) }} />
          <p className="project-hint" id={id + '-hint'}>{t("Use up to 2,000 characters.")}</p>
          {invalid && <p className="project-field-error" id={id + '-error'} role="alert">{t(invalid)}</p>}
        </div>
        {!changed && write.error?.status !== 422 && <ProjectNotice error={write.error} />}
        <div className="project-actions">
          <button className="auth-primary" disabled={disabled || sameRevision} type="submit">{write.pending ? t('Submitting…') : reviewLatest ? t('Submit decision again') : t('Submit decision')}</button>
        </div>
      </form>}
    </>}
  </section>
}

// Only mount after the host grants access to the history view for this session and request.
export function MaterialRequestHistoryPanel({ api, requestId }) {
  const id = useId()
  const [number, setNumber] = useState(1)
  const load = useCallback(signal => api.history(requestId, { page: number }, signal), [api, requestId, number])
  const read = useProjectRead(load)
  return <section className="project-panel" aria-labelledby={id}>
    <h2 id={id}>{t("Decision history")}</h2>
    {read.status === 'loading' && <ProjectLoading label={t("decision history")} />}
    {read.status === 'error' && (inaccessible(read.error) ? <ProjectNotice error={read.error} /> : <ProjectFailure error={read.error} onRetry={read.reload} />)}
    {read.status === 'ready' && <>
      <button className="project-refresh" onClick={read.reload}>{t("Refresh decision history")}</button>
      {read.data.data.length ? <ol>{read.data.data.map(row => <li key={row.materialRequestDecisionId}>
        <p><strong>{t(statusLabel(row.decision))}</strong> · <time dateTime={row.decidedAt}>{historyDate.format(new Date(row.decidedAt))}</time></p>
        <p>{t("Decided by")}{' '}{row.decidedByUserId}</p>
        {row.comments && <p className="mr-decision-comment">{row.comments}</p>}
      </li>)}</ol> : <p role="status">{t("No decisions on this page.")}</p>}
      <ProjectPagination page={read.data.page} onPage={setNumber} label={t("Decision history")} />
    </>}
  </section>
}
