import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { statusLabel } from '../material-requests/materialRequestValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Eyebrow, Failure, Instant, LinkButton, Loading, Notice, RequestStatus, ShortId } from '../manager-workspace/ManagerKit.jsx'
import { editableStatuses, isOwner } from './siteModel.js'
import { MaterialVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const lifecycle = ['DRAFT', 'PENDING_APPROVAL', 'DECIDED']

/** SE-06 · Request Tracking & Manager Feedback. Feedback and history come only from recorded decisions. */
export function RequestTrackingPage({ api, tasks, projects, requestId, user }) {
  const [submitted] = useState(() => history.state?.notice === 'submitted')
  const read = useProjectRead(useCallback(signal => api.detail(requestId, signal), [api, requestId]))
  const request = read.data?.request
  const projectId = request?.projectId ?? null; const taskId = request?.taskId ?? null
  const owner = request ? isOwner(request, user.id) : false
  const project = useProjectRead(useCallback(signal => projectId ? projects.detail(projectId, signal) : Promise.resolve(null), [projects, projectId]))
  const task = useProjectRead(useCallback(signal => taskId ? tasks.detail(taskId, signal).then(value => value.task) : Promise.resolve(null), [tasks, taskId]))
  const showHistory = Boolean(request) && request.status !== 'DRAFT' && owner
  const decisions = useProjectRead(useCallback(signal => showHistory ? api.history(requestId, { page: 1, pageSize: 25 }, signal) : Promise.resolve(null), [api, requestId, showHistory]))
  usePageTrail([{ label: t('Material Requests'), href: projectId ? `/projects/${projectId}/material-requests` : '/projects' }, { label: t('Request Review Studio') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('Material Request')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={read.error} onRetry={read.reload} /></div>
  const name = project.data?.project.name
  const editable = owner && editableStatuses.includes(request.status) && project.data?.project.status === 'ACTIVE'
  const latest = decisions.data?.data[0]
  const stage = request.status === 'DRAFT' ? 0 : request.status === 'PENDING_APPROVAL' ? 1 : 2

  return <div className="aw-page aw-page--reading">
    <TopbarActions>{editable && <LinkButton href={`/material-requests/${requestId}/edit`} variant="primary" icon="edit">
      {request.status === 'MODIFICATION_REQUESTED' ? t('Edit & Resubmit Request') : t('Open in Request Builder')}</LinkButton>}</TopbarActions>
    {submitted && request.status === 'PENDING_APPROVAL' && <Notice tone="success">{t('Submitted for approval. The request is frozen until a Manager decides.')}</Notice>}
    <article className="aw-paper" aria-labelledby="tracking-title">
      <header className="aw-paper__letterhead">
        <div><Eyebrow>{t('Material Request Document')}</Eyebrow>
          <p className="aw-paper__chips"><RequestStatus status={request.status} />{!owner && <span className="aw-pill aw-pill--outline">{t('Read-only')}</span>}</p>
          <h1 id="tracking-title" className="aw-paper__title" tabIndex={-1}>{name ? <bdi>{name}</bdi> : t('Material Request')}</h1></div>
        <dl className="aw-paper__meta aw-mono">
          <div><dt>{t('Requested by')}</dt><dd><bdi>{request.requestedByName}</bdi>{owner ? ` · ${t('You')}` : ''}</dd></div>
          <div><dt>{t('Required date')}</dt><dd><Day value={request.requiredDate} fallback="Not set" /></dd></div>
          <div><dt>{t('Created')}</dt><dd><Instant value={request.createdAt} /></dd></div>
        </dl>
      </header>
      <ol className="sw-lifecycle sw-lifecycle--wide" aria-label={t('Request lifecycle')}>{lifecycle.map((step, index) => <li key={step} aria-current={index === stage ? 'step' : undefined}
        className={index < stage ? 'is-done' : index === stage ? 'is-current' : ''}><span className="sw-lifecycle__dot" aria-hidden="true">{index < stage ? <Symbol name="checkCircle" size={16} /> : index + 1}</span>
        <span>{step === 'DECIDED' ? (stage === 2 ? t(statusLabel(request.status)) : t('Manager decision')) : t(statusLabel(step))}</span></li>)}</ol>
      <p className="sw-meta-line"><Symbol name="assignment" size={16} />{request.taskId
        ? <>{t('Linked Task (immutable after first submission)')}: <a className="aw-text-link" href={'/tasks/' + request.taskId} onClick={followLink}>{task.data ? <bdi>{task.data.title}</bdi> : t('Open linked Task')}</a></>
        : t('No linked task')}</p>
      <section aria-labelledby="lines-heading">
        <h2 id="lines-heading" className="aw-section-title">{t('Requested material lines ({count})', { count: formatNumber(request.items.length) })}</h2>
        {request.items.length ? <ul className="sw-doc-lines">{request.items.map(item => <li key={item.materialRequestItemId}>
          <MaterialVisual name={item.materialName} className="sw-line__thumb" sizes="64px" />
          <div className="aw-grow"><p className="aw-strong"><bdi>{item.materialName}</bdi></p><p className="aw-small aw-muted">{item.specification ? <bdi>{item.specification}</bdi> : t('No specifications')}</p></div>
          <p className="sw-qty"><span className="aw-mono">{item.requestedQuantity}</span> <span className="aw-muted">{item.unit}</span></p>
        </li>)}</ul> : <p className="aw-muted">{t('This request has no items yet.')}</p>}
      </section>
      {showHistory && <>
        {latest?.comments && ['MODIFICATION_REQUESTED', 'REJECTED', 'APPROVED'].includes(request.status) && <section className={`sw-feedback sw-feedback--${request.status === 'APPROVED' ? 'success' : request.status === 'REJECTED' ? 'error' : 'accent'}`} aria-labelledby="feedback-title">
          <h2 id="feedback-title">{request.status === 'MODIFICATION_REQUESTED' ? t('Manager Modification Feedback') : t('Manager Decision Comment')}</h2>
          <blockquote><bdi>{latest.comments}</bdi></blockquote>
          <p className="aw-small aw-muted">{t('Decided by Manager')} <ShortId value={latest.decidedByUserId} /> · <Instant value={latest.decidedAt} /></p>
          {editable && request.status === 'MODIFICATION_REQUESTED' && <LinkButton href={`/material-requests/${requestId}/edit`} variant="primary" icon="edit">{t('Edit & Resubmit Request')}</LinkButton>}
        </section>}
        <section aria-labelledby="history-title">
          <h2 id="history-title" className="aw-section-title">{t('Recorded Decision History')}</h2>
          {decisions.status === 'loading' && <Loading label={t('decision history')} />}
          {decisions.status === 'error' && <Failure error={decisions.error} onRetry={decisions.reload} />}
          {decisions.status === 'ready' && (decisions.data.data.length ? <ol className="aw-history">{decisions.data.data.map(row => <li key={row.materialRequestDecisionId}>
            <p className="aw-history__line"><RequestStatus status={row.decision} /><span className="aw-mono aw-muted"><Instant value={row.decidedAt} /></span></p>
            <p className="aw-small aw-muted">{t('Manager')} <ShortId value={row.decidedByUserId} /></p>
            <p>{row.comments ? <bdi>{row.comments}</bdi> : <span className="aw-muted">{t('No comment recorded.')}</span>}</p>
          </li>)}</ol> : <p className="aw-muted aw-dashed">{t('No Manager decisions recorded yet for this request.')}</p>)}
        </section>
      </>}
      {!owner && request.status !== 'DRAFT' && <p className="aw-small aw-muted">{t('Decision history is visible to the requesting engineer and Managers.')}</p>}
      {!editable && owner && editableStatuses.includes(request.status) && project.data?.project.status !== 'ACTIVE' && <Notice>{t('This Project is completed. New requests and edits are unavailable.')}</Notice>}
    </article>
  </div>
}
