import { useCallback, useMemo, useState } from 'react'
import { followLink, navigate, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { createSupplierApi } from '../supplier-catalog/supplierApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs, createRfqApi } from './rfqApi.js'
import { RfqDraftForm } from './RfqDraftForm.jsx'
import './rfq.css'

const labels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled', PENDING: 'Pending', INVITED: 'Invited', REVOKED: 'Revoked' }
const projectPath = projectId => '/projects/' + projectId
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })
const Link = ({ href, children }) => <a className="project-text-link rfq-link" href={href} onClick={followLink}>{children}</a>

export function RfqRoute({ auth, projectId, rfqId, supplier = false }) {
  const api = useMemo(() => createRfqApi(auth.request), [auth.request])
  const supplierApi = useMemo(() => createSupplierApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  if (!(supplier ? canViewSupplierRfqs(user) : canViewBuyerRfqs(user)))
    return <section className="projects-page"><h1>RFQ access unavailable</h1><Link href="/">Back to account</Link></section>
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
    <Link href={supplier ? '/' : projectPath(projectId)}>{supplier ? '← Back to account' : '← Back to Project'}</Link>
    <header className="project-page-header"><div><h1>{supplier ? 'RFQ invitations' : 'Project RFQs'}</h1></div>
      {read.data?.canCreate && !creating && <button type="button" className="auth-primary" onClick={() => setCreating(true)}>Create RFQ draft</button>}
    </header>
    {creating && <RfqDraftForm api={api} supplierApi={supplierApi} projectId={projectId} onSave={save} write={write} onError={onError}
      onClose={() => { setCreating(false); write.clear(); read.reload() }} />}
    {read.status === 'loading' && <ProjectLoading label="RFQs" />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.data && <>
      {!read.data.data.length && <p className="project-state">{supplier ? 'You have no RFQ invitations.' : 'This Project has no RFQs.'}</p>}
      <ul className="rfq-list">{read.data.data.map(row => <li className="project-panel" key={row.rfqId}>
        <Link href={(supplier ? '/supplier' : '') + '/rfqs/' + row.rfqId}>{row.title}</Link>
        <p>{labels[row.status]} · {row.currencyCode} · Due <time dateTime={row.submissionDeadline}>{date.format(new Date(row.submissionDeadline))}</time></p>
      </li>)}</ul>
      <ProjectPagination page={read.data.page} onPage={setNumber} label="RFQs" />
    </>}
  </section>
}

function RfqDetail({ api, supplierApi, onError, supplier, rfqId }) {
  const [editing, setEditing] = useState(false)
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

  return <section className="projects-page">
    <Link href={listPath}>← Back to RFQs</Link>
    {read.status === 'loading' && <ProjectLoading label="RFQ details" />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {rfq && <>
      <header className="project-page-header">
        <div><p>{labels[rfq.status]}</p><h1>{rfq.title}</h1>
          <p>{rfq.currencyCode} · Due <time dateTime={rfq.submissionDeadline}>{date.format(new Date(rfq.submissionDeadline))}</time></p>
        </div>
        {!supplier && !editing && <div className="project-actions">
          {rfq.canEdit && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setEditing(true) }}>Edit draft</button>}
          {rfq.canIssue && <button type="button" className="auth-primary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('issue') }}>Issue RFQ</button>}
          {rfq.canCancel && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('cancel') }}>Cancel RFQ</button>}
        </div>}
      </header>
      {!editing && !supplier && <p><Link href={newConversationPath('RFQ', rfq.rfqId)}>Start conversation</Link></p>}
      {!editing && !supplier && rfq.status === 'ISSUED' && <p>
        <Link href={`/rfqs/${rfq.rfqId}/quotation-comparison`}>Compare quotations</Link>
      </p>}
      {!editing && (supplier || rfq.status !== 'DRAFT') && <p>
        <Link href={`${supplier ? '/supplier' : ''}/rfqs/${rfq.rfqId}/quotations`}>
          {supplier ? 'Your quotation' : 'Submitted quotations'}
        </Link>
      </p>}
      {editing && rfq.canEdit
        ? <RfqDraftForm api={api} supplierApi={supplierApi} projectId={rfq.projectId} initial={rfq} write={write} onError={onError}
            onSave={body => change(signal => api.replace(rfqId, body, read.data.etag, signal), true)}
            onReload={() => change(signal => api.buyerDetail(rfqId, signal))}
            onClose={() => { setEditing(false); write.clear() }} />
        : <>
          <ProjectNotice error={write.error} />
          {write.error && <button type="button" className="auth-secondary" onClick={() => { write.clear(); read.reload() }}>Reload latest RFQ</button>}
          <section className="project-panel"><h2>Requested materials</h2>
            {!rfq.items.length && <p>No materials selected.</p>}
            <ul className="rfq-list">{rfq.items.map(item => <li key={item.rfqItemId}>
              <strong>{item.materialName}</strong> · {item.requestedQuantity} {item.unit}
              {item.specification && <p>{item.specification}</p>}
              {item.requiredDeliveryDate && <p>Required delivery <time dateTime={item.requiredDeliveryDate}>{item.requiredDeliveryDate}</time></p>}
              {!supplier && <ul>{rfq.sources.filter(source => source.rfqItemId === item.rfqItemId).map(source =>
                <li key={source.materialRequestItemId}><Link href={'/material-requests/' + source.materialRequestId}>Request {source.materialRequestId.slice(0, 8)}</Link> · {source.allocatedQuantity} {item.unit}</li>)}</ul>}
            </li>)}</ul>
          </section>
          {!supplier && <section className="project-panel"><h2>Invited suppliers</h2>
            {!rfq.suppliers.length && <p>No suppliers selected.</p>}
            <ul>{rfq.suppliers.map(row => <li key={row.supplierId}>{row.companyName} · {labels[row.status]}</li>)}</ul>
          </section>}
        </>}
      {confirm && <ProjectConfirm title={confirm === 'issue' ? 'Issue this RFQ?' : 'Cancel this RFQ?'}
        confirmLabel={confirm === 'issue' ? 'Confirm issue' : 'Confirm cancellation'} pending={write.pending}
        onCancel={() => setConfirm('')} onConfirm={() => change(signal => api.transition(rfqId, confirm, read.data.etag, signal))}>
        <p>{confirm === 'issue' ? 'Issuing claims the selected quantities and gives the selected suppliers access to the RFQ.' : 'Cancelling removes supplier access and releases effective allocations.'}</p>
      </ProjectConfirm>}
    </>}
  </section>
}
