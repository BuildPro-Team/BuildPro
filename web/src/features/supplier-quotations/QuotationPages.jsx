import { useCallback, useMemo, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../rfq-management/rfqApi.js'
import { createQuotationApi } from './quotationApi.js'
import { QuotationDraftForm } from './QuotationDraftForm.jsx'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { EmptyState } from '../../components/EmptyState.jsx'

const date = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
const link = (href, text) => <a className="project-text-link" href={href} onClick={followLink}>{text}</a>
const time = value => <time dateTime={value}>{date.format(new Date(value))}</time>

export function QuotationRoute({ auth, rfqId, quotationId, supplier }) {
  const api = useMemo(() => createQuotationApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  if (!(supplier ? canViewSupplierRfqs(user) : canViewBuyerRfqs(user)))
    return <section className="projects-page"><h1>{t("Quotation access unavailable")}</h1>{link('/', t('Back to account'))}</section>
  return supplier ? <SupplierQuotationPage key={rfqId} api={api} rfqId={rfqId} onError={onError} />
    : <BuyerQuotationPage key={quotationId ?? rfqId} api={api} rfqId={rfqId} quotationId={quotationId} onError={onError} />
}

function SupplierQuotationPage({ api, rfqId, onError }) {
  const [editing, setEditing] = useState(false)
  const [confirm, setConfirm] = useState(false)
  const write = useProjectWrite()
  const load = useCallback(async signal => {
    const workspace = await api.workspace(rfqId, signal)
    const detail = workspace.quotationId ? await api.supplierDetail(workspace.quotationId, rfqId, signal) : null
    return { workspace, detail }
  }, [api, rfqId])
  const read = useProjectRead(load, null, onError)
  const { workspace, detail } = read.data ?? {}
  const quote = detail?.quotation

  async function run(operation, close) {
    const result = await write.run(operation)
    setConfirm(false)
    if (result.error && [401, 403, 404].includes(result.error.status)) {
      setEditing(false)
      read.fail(result.error)
    }
    if (!result.ok) return
    read.replace(result.value)
    if (close || result.value.detail?.quotation.canEdit === false) setEditing(false)
  }

  function save(input) {
    return run(async signal => {
      const saved = quote
        ? await api.replace(quote.quotationId, rfqId, input, detail.etag, signal)
        : await api.create(rfqId, input, signal)
      return { workspace: { ...workspace, canCreate: false, quotationId: saved.quotation.quotationId }, detail: saved }
    }, true)
  }

  return <section className="projects-page">
    {link('/supplier/rfqs/' + rfqId, t('← Back to RFQ'))}
    {read.status === 'loading' && <ProjectLoading label={t("quotation")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {workspace && <>
      <header className="project-page-header"><div><h1>{t("Supplier quotation")}</h1><p><bdi>{workspace.title}</bdi> · {workspace.currencyCode}</p>
        <p>{t("Due")}{' '}{time(workspace.submissionDeadline)}</p></div>
        {!editing && <div className="project-actions">
          {(workspace.canCreate || quote?.canEdit) && <button type="button" className="auth-secondary" disabled={write.pending}
            onClick={() => { write.clear(); setEditing(true) }}>{quote ? t('Edit draft quotation') : t('Create draft quotation')}</button>}
          {quote?.canSubmit && <button type="button" className="auth-primary" disabled={write.pending}
            onClick={() => { write.clear(); setConfirm(true) }}>{t("Submit quotation")}</button>}
        </div>}
      </header>
      {editing ? <QuotationDraftForm workspace={workspace} initial={quote} write={write} onSave={save}
        onReload={() => run(load, false)} onClose={() => { write.clear(); setEditing(false) }} />
        : <>
          <ProjectNotice error={write.error} />
          {write.error && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => run(load, false)}>{t("Reload latest quotation")}</button>}
          {quote ? <OfferedTerms value={quote} /> : <p>{workspace.canCreate ? t('You have no quotation for this RFQ.') : t('The response deadline has passed.')}</p>}
        </>}
      {confirm && <ProjectConfirm title={t("Submit this quotation?")} confirmLabel={t("Confirm submission")}
        onCancel={() => setConfirm(false)} pending={write.pending} onConfirm={() => run(async signal => ({
          workspace, detail: await api.submit(quote.quotationId, rfqId, detail.etag, signal),
        }), true)}>
        <p>{t("Submitting sends these terms to the buyer. Submitted terms are read-only.")}</p>
      </ProjectConfirm>}
    </>}
  </section>
}

function OfferedTerms({ value }) {
  return <section className="project-panel">
    <h2>{value.submittedAt ? t('Submitted quotation') : t('Draft quotation')}</h2>
    {value.submittedAt && <p>{t("Submitted")}{' '}{time(value.submittedAt)}</p>}
    {value.paymentTerms && <p style={{ whiteSpace: 'pre-wrap' }}>{t("Payment terms ·")}{' '}{value.paymentTerms}</p>}
    {!value.items.length && <p>{t("No lines offered yet.")}</p>}
    <ul className="rfq-list">{value.items.map(row => <li key={row.quotationItemId}>
      <strong>{row.materialName}</strong>
      <p>{row.offeredQuantity} {row.unit} · {row.unitPrice} {value.currencyCode}{' '}{t("per")}{' '}{row.unit}</p>
      {row.estimatedDeliveryDays != null && <p>{t('Estimated delivery in {days} days', { days: row.estimatedDeliveryDays })}</p>}
    </li>)}</ul>
  </section>
}

function BuyerQuotationPage({ api, rfqId, quotationId, onError }) {
  const [page, setPage] = useState(1)
  const load = useCallback(signal => quotationId ? api.buyerDetail(quotationId, signal) : api.buyerList(rfqId, page, signal),
    [api, quotationId, rfqId, page])
  const read = useProjectRead(load, null, onError)
  const result = read.data
  const parent = result?.rfqId ?? rfqId
  return <section className="projects-page">
    {link(parent ? '/rfqs/' + parent + (quotationId ? '/quotations' : '') : '/projects', quotationId ? t('← Back to quotations') : t('← Back to RFQ'))}
    <header className="project-page-header"><div><h1>{quotationId ? t('Quotation details') : t('Submitted quotations')}</h1>
      {result && <p><bdi>{result.title}</bdi> · {result.currencyCode}</p>}</div></header>
    {read.status === 'loading' && <ProjectLoading label={t("quotations")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {result?.rfqStatus === 'CANCELLED' && <ProjectNotice>{t("Cancelled RFQ · Submitted terms are available as history.")}</ProjectNotice>}
    {result && (quotationId ? <><p>{t("Supplier ·")}{' '}{result.supplierName}</p><OfferedTerms value={result} /></> : <>
      {!result.data.length && <EmptyState title={t("No submitted quotations.")} />}
      <ul className="rfq-list">{result.data.map(row => <li className="project-panel" key={row.quotationId}>
        {link('/quotations/' + row.quotationId, row.supplierName)}
        <p>{t('{count} offered lines · Submitted {date}', { count: row.itemCount, date: date.format(new Date(row.submittedAt)) })}</p>
      </li>)}</ul>
      <ProjectPagination page={result.page} onPage={setPage} label={t("Submitted quotations")} />
    </>)}
  </section>
}
