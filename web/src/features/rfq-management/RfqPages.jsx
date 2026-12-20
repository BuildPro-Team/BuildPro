import { useCallback, useMemo, useState } from 'react'
import { followLink, navigate, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { createSupplierApi } from '../supplier-catalog/supplierApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs, createRfqApi } from './rfqApi.js'
import { RfqDraftForm } from './RfqDraftForm.jsx'
import './rfq.css'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'
import { StatusBadge } from '../../components/StatusBadge.jsx'

const labels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled', PENDING: 'Pending', INVITED: 'Invited', REVOKED: 'Revoked' }
const projectPath = projectId => '/projects/' + projectId
const date = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
const Link = ({ href, children }) => <a className="project-text-link rfq-link" href={href} onClick={followLink}>{children}</a>

export function RfqRoute({ auth, projectId, rfqId, supplier = false }) {
  const api = useMemo(() => createRfqApi(auth.request), [auth.request])
  const supplierApi = useMemo(() => createSupplierApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  if (!(supplier ? canViewSupplierRfqs(user) : canViewBuyerRfqs(user)))
    return <section className="projects-page"><h1>{t("RFQ access unavailable")}</h1><Link href="/">{t("Back to account")}</Link></section>
  const props = { api, supplierApi, onError, supplier }
  return rfqId
    ? <RfqDetail key={rfqId} rfqId={rfqId} {...props} />
    : <RfqList key={projectId ?? 'invitations'} projectId={projectId} {...props} />
}

function RfqList({ api, supplierApi, onError, supplier, projectId }) {
  const [number, setNumber] = useState(1)
  const [creating, setCreating] = useState(false)
  const write = useProjectWrite()
  const load = useCallback(signal => supplier ? api.supplierList(number, signal) : api.buyerList(projectId, number, signal),
    [api, projectId, number, supplier])
  const read = useProjectRead(load, null, onError)

  async function save(body) {
    const result = await write.run(signal => api.create(projectId, body, signal))
    if (result.error && [401, 403, 404].includes(result.error.status)) {
      setCreating(false)
      read.fail(result.error)
    }
    if (result.ok) navigate('/rfqs/' + result.value.rfq.rfqId)
  }

  return <section className="projects-page">
    <Link href={supplier ? '/' : projectPath(projectId)}>{supplier ? t('← Back to account') : t('← Back to Project')}</Link>
    <header className="project-page-header"><div><h1>{supplier ? t('RFQ invitations') : t('Project RFQs')}</h1></div>
      {read.data?.canCreate && !creating && <button type="button" className="auth-primary" onClick={() => setCreating(true)}>{t("Create RFQ draft")}</button>}
    </header>
    {creating && <RfqDraftForm api={api} supplierApi={supplierApi} projectId={projectId} onSave={save} write={write} onError={onError}
      onClose={() => { setCreating(false); write.clear(); read.reload() }} />}
    {read.status === 'loading' && <ProjectLoading label={t("RFQs")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.data && <>
      {!read.data.data.length && <EmptyState title={supplier ? t('You have no RFQ invitations.') : t('This Project has no RFQs.')} />}
      <ul className="rfq-list">{read.data.data.map(row => <li className="project-panel bp-record" key={row.rfqId}>
        <span className="bp-record__icon" aria-hidden="true"><Icon name="rfq" size={20} /></span>
        <Link href={(supplier ? '/supplier' : '') + '/rfqs/' + row.rfqId}><bdi>{row.title}</bdi></Link>
        <p className="bp-status-line"><StatusBadge status={row.status}>{t(labels[row.status])}</StatusBadge><span>{row.currencyCode}{' '}{t("· Due")}{' '}<time dateTime={row.submissionDeadline}>{date.format(new Date(row.submissionDeadline))}</time></span></p>
      </li>)}</ul>
      <ProjectPagination page={read.data.page} onPage={setNumber} label={t("RFQs")} />
    </>}
  </section>
}

function RfqDetail({ api, supplierApi, onError, supplier, rfqId }) {
  const [editing, setEditing] = useState(false)
  const [edited, setEdited] = useState(false)
  const [confirm, setConfirm] = useState('')
  const write = useProjectWrite()
  const load = useCallback(signal => supplier ? api.supplierDetail(rfqId, signal) : api.buyerDetail(rfqId, signal), [api, rfqId, supplier])
  const read = useProjectRead(load, null, onError)
  const rfq = supplier ? read.data : read.data?.rfq
  const listPath = supplier ? '/supplier/rfqs' : rfq ? projectPath(rfq.projectId) + '/rfqs' : '/projects'

  async function change(operation, closeEditor = false) {
    const result = await write.run(operation)
    if (result.error) {
      setConfirm('')
      if ([401, 403, 404].includes(result.error.status)) { setEditing(false); read.fail(result.error) }
      return
    }
    if (result.ok) {
      read.replace(result.value)
      setConfirm('')
      if (closeEditor || !result.value.rfq.canEdit) setEditing(false)
    }
  }

  function reloadDraft() {
    return change(signal => api.buyerDetail(rfqId, signal), edited)
  }

  return <section className="projects-page">
    <Link href={listPath}>{t("← Back to RFQs")}</Link>
    {read.status === 'loading' && <ProjectLoading label={t("RFQ details")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {rfq && <>
      <header className="project-page-header">
        <div><StatusBadge status={rfq.status}>{t(labels[rfq.status])}</StatusBadge><h1><bdi>{rfq.title}</bdi></h1>
          <p>{rfq.currencyCode}{' '}{t("· Due")}{' '}<time dateTime={rfq.submissionDeadline}>{date.format(new Date(rfq.submissionDeadline))}</time></p>
        </div>
        {!supplier && !editing && <div className="project-actions">
          {rfq.canEdit && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setEdited(false); setEditing(true) }}>{t("Edit draft")}</button>}
          {rfq.canIssue && <button type="button" className="auth-primary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('issue') }}>{t("Issue RFQ")}</button>}
          {rfq.canCancel && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('cancel') }}>{t("Cancel RFQ")}</button>}
        </div>}
      </header>
      {!editing && !supplier && <p><Link href={newConversationPath('RFQ', rfq.rfqId)}>{t("Start conversation")}</Link></p>}
      {!editing && !supplier && rfq.status === 'ISSUED' && <p>
        <Link href={`/rfqs/${rfq.rfqId}/quotation-comparison`}>{t("Compare quotations")}</Link>
      </p>}
      {!editing && (supplier || rfq.status !== 'DRAFT') && <p>
        <Link href={`${supplier ? '/supplier' : ''}/rfqs/${rfq.rfqId}/quotations`}>
          {supplier ? t('Your quotation') : t('Submitted quotations')}
        </Link>
      </p>}
      {editing && rfq.canEdit
        ? <div onChange={event => { if (event.target.type !== 'search') setEdited(true) }}
            onClick={event => { if (event.target.closest('.rfq-quantity button[aria-label]')) setEdited(true) }}>
            <RfqDraftForm key={read.data.etag} api={api} supplierApi={supplierApi} projectId={rfq.projectId} initial={rfq} write={write} onError={onError}
              onSave={body => change(signal => api.replace(rfqId, body, read.data.etag, signal), true)}
              onReload={() => edited ? setConfirm('reload') : reloadDraft()}
              onClose={() => { setEditing(false); write.clear() }} />
          </div>
        : <>
          <ProjectNotice error={write.error} />
          {write.error && <button type="button" className="auth-secondary" onClick={() => { write.clear(); read.reload() }}>{t("Reload latest RFQ")}</button>}
          <section className="project-panel"><h2>{t("Requested materials")}</h2>
            {!rfq.items.length && <p>{t("No materials selected.")}</p>}
            <ul className="rfq-list">{rfq.items.map(item => <li key={item.rfqItemId}>
              <strong>{item.materialName}</strong> · {item.requestedQuantity} {item.unit}
              {item.specification && <p>{item.specification}</p>}
              {item.requiredDeliveryDate && <p>{t("Required delivery")}{' '}<time dateTime={item.requiredDeliveryDate}>{item.requiredDeliveryDate}</time></p>}
              {!supplier && <ul>{rfq.sources.filter(source => source.rfqItemId === item.rfqItemId).map(source =>
                <li key={source.materialRequestItemId}><Link href={'/material-requests/' + source.materialRequestId}>{t("Request")}{' '}{source.materialRequestId.slice(0, 8)}</Link> · {source.allocatedQuantity} {item.unit}</li>)}</ul>}
            </li>)}</ul>
          </section>
          {!supplier && <section className="project-panel"><h2>{t("Invited suppliers")}</h2>
            {!rfq.suppliers.length && <p>{t("No suppliers selected.")}</p>}
            <ul>{rfq.suppliers.map(row => <li key={row.supplierId}>{row.companyName} · {t(labels[row.status])}</li>)}</ul>
          </section>}
        </>}
      {confirm === 'reload' ? <ProjectConfirm title={t('Reload latest RFQ')} confirmLabel={t('Reload')} pending={write.pending}
        onCancel={() => setConfirm('')} onConfirm={reloadDraft}>
        <p>{t('Reloading replaces your unsaved RFQ changes with the saved draft.')}</p>
      </ProjectConfirm> : confirm && <ProjectConfirm title={confirm === 'issue' ? t('Issue this RFQ?') : t('Cancel this RFQ?')}
        confirmLabel={confirm === 'issue' ? t('Confirm issue') : t('Confirm cancellation')} pending={write.pending}
        onCancel={() => setConfirm('')} onConfirm={() => change(signal => api.transition(rfqId, confirm, read.data.etag, signal))}>
        <p>{confirm === 'issue' ? t('Issuing claims the selected quantities and gives the selected suppliers access to the RFQ.') : t('Cancelling removes supplier access and releases effective allocations.')}</p>
      </ProjectConfirm>}
    </>}
  </section>
}
