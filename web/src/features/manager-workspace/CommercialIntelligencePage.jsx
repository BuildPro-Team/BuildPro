import { useCallback, useState } from 'react'
import { followLink, newConversationPath } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, getLocale, t } from '../../i18n/i18n.js'
import { Day, Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Pager, Pill, ShortId } from './ManagerKit.jsx'
import { averageLeadDays, formatMoney, offerScope, offerTotal } from './managerPresentation.js'
import { rfqLabel, rfqTone } from './managerLabels.js'

const invitationLabel = { INVITED: 'Invited', PENDING: 'Pending issue', REVOKED: 'Revoked' }
const invitationTone = { INVITED: 'primary', PENDING: 'neutral', REVOKED: 'error' }

/** ARCH-05 · Commercial Intelligence: read-only RFQ & quotation oversight for one Project. */
export function CommercialIntelligencePage({ rfqs, quotations, orders, projects, projectId }) {
  const [page, setPage] = useState(1); const [chosen, setChosen] = useState(null); const [now] = useState(() => Date.now())
  const projectRead = useProjectRead(useCallback(signal => projects.detail(projectId, signal), [projects, projectId]))
  const list = useProjectRead(useCallback(signal => rfqs.buyerList(projectId, page, signal), [rfqs, projectId, page]))
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Commercial Intelligence (RFQs)') }])
  const rows = list.data?.data ?? []
  const selected = rows.some(row => row.rfqId === chosen) ? chosen : rows[0]?.rfqId ?? null

  return <div className="aw-page">
    <TopbarActions><span className="aw-role-chip">{t('Manager · Read-only')}</span></TopbarActions>
    <section className="aw-banner aw-banner--plain" aria-labelledby="rfq-title">
      <div className="aw-banner__text">
        <Eyebrow>{t('Commercial Intelligence Workspace')} · <ShortId value={projectId} /></Eyebrow>
        <h1 id="rfq-title" tabIndex={-1}>{t('RFQ & Quotation Oversight')}</h1>
        <p className="aw-lede">{t('Open RFQs are ISSUED packages with a future submission deadline. RFQ creation and purchase order issuance require Procurement Officer authority.')}</p>
      </div>
    </section>
    {projectRead.status === 'error' && <Failure error={projectRead.error} onRetry={projectRead.reload} />}
    {list.status === 'loading' && <Loading label={t('RFQs')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.status === 'ready' && !rows.length && <Empty title={t('No RFQs yet.')} message={t('Procurement Officers create RFQs from approved demand in this Project.')} icon="requestQuote" />}
    {rows.length > 0 && <>
      <ul className="aw-strip" aria-label={t('RFQs in this Project')}>{rows.map(rfq => {
        const open = rfq.status === 'ISSUED' && Date.parse(rfq.submissionDeadline) > now
        return <li key={rfq.rfqId}><button type="button" className="aw-strip__card" aria-pressed={rfq.rfqId === selected} onClick={() => setChosen(rfq.rfqId)}>
          <span className="aw-strip__line"><ShortId value={rfq.rfqId} /><Pill tone={rfqTone[rfq.status]}>{t(rfqLabel[rfq.status])}</Pill></span>
          <span className="aw-strip__title"><bdi>{rfq.title}</bdi></span>
          <span className="aw-strip__line aw-mono aw-small"><span>{t('Due')} <Instant value={rfq.submissionDeadline} /></span><span>{rfq.currencyCode}</span></span>
          {open && <span className="aw-small aw-text-success">{t('Open for quotations')}</span>}
        </button></li>
      })}</ul>
      <Pager page={list.data.page} onPage={setPage} label={t('RFQ pagination')} />
      {selected && <RfqWorkspace key={selected} rfqs={rfqs} quotations={quotations} orders={orders} rfqId={selected} />}
    </>}
  </div>
}

function RfqWorkspace({ rfqs, quotations, orders, rfqId }) {
  const detail = useProjectRead(useCallback(signal => rfqs.buyerDetail(rfqId, signal), [rfqs, rfqId]))
  const submitted = useProjectRead(useCallback(signal => quotations.buyerList(rfqId, 1, signal), [quotations, rfqId]))
  const hasQuotes = (submitted.data?.page?.totalItems ?? submitted.data?.data?.length ?? 0) > 0
  const comparison = useProjectRead(useCallback(signal => hasQuotes ? orders.compare(rfqId, signal) : Promise.resolve(null), [orders, rfqId, hasQuotes]))
  if (detail.status === 'loading') return <Loading label={t('RFQ details')} />
  if (detail.status === 'error') return <Failure error={detail.error} onRetry={detail.reload} />
  const rfq = detail.data.rfq
  const requestIds = [...new Set(rfq.sources.map(source => source.materialRequestId))]
  return <div className="aw-commercial">
    <div className="aw-split aw-split--8-4">
      <section className="aw-card aw-card--pad" aria-labelledby="rfq-package">
        <header className="aw-card__header">
          <div><p className="aw-mono aw-muted aw-small">{t('Approved demand sources: {count} Material Request(s) · Currency {currency}', { count: requestIds.length, currency: rfq.currencyCode })}</p>
            <h2 id="rfq-package"><bdi>{rfq.title}</bdi></h2></div>
          <Pill tone="warning" mono>{t('Deadline')} <Instant value={rfq.submissionDeadline} /></Pill>
        </header>
        <ul className="aw-lines aw-lines--rich">{rfq.items.map(item => <li key={item.rfqItemId}>
          <div><p className="aw-strong"><bdi>{item.materialName}</bdi></p><p className="aw-muted aw-small">{item.specification ? <bdi>{item.specification}</bdi> : t('No specifications')}</p></div>
          <div className="aw-end"><p className="aw-mono">{item.requestedQuantity} {item.unit}</p>{item.requiredDeliveryDate && <p className="aw-muted aw-small">{t('Needed by')} <Day value={item.requiredDeliveryDate} /></p>}</div>
        </li>)}</ul>
        <div className="aw-actions"><LinkButton href={newConversationPath('RFQ', rfqId)} icon="chat">{t('Message about this RFQ')}</LinkButton></div>
        {requestIds.length > 0 && <p className="aw-small aw-muted aw-links-inline">{t('Sources:')} {requestIds.map(id => <LinkButton key={id} href={`/material-requests/${id}`} variant="link"><ShortId value={id} /></LinkButton>)}</p>}
      </section>
      <section className="aw-card aw-card--pad aw-card--subtle" aria-labelledby="rfq-suppliers">
        <header className="aw-card__header"><h3 id="rfq-suppliers">{t('Invited Suppliers')}</h3><span className="aw-mono aw-muted aw-small">{t('{count} invited', { count: rfq.suppliers.length })}</span></header>
        {rfq.suppliers.length ? <ul className="aw-list">{rfq.suppliers.map(supplier => <li key={supplier.supplierId} className="aw-list-row">
          <span className="aw-grow"><bdi>{supplier.companyName}</bdi></span><Pill tone={invitationTone[supplier.status] ?? 'neutral'}>{t(invitationLabel[supplier.status] ?? supplier.status)}</Pill></li>)}</ul>
          : <p className="aw-muted">{t('No suppliers invited in this RFQ state.')}</p>}
      </section>
    </div>
    <section className="aw-card aw-card--pad" aria-labelledby="rfq-quotes">
      <header className="aw-card__header">
        <div><h3 id="rfq-quotes">{t('Submitted Quotations Comparison')}</h3>
          <p className="aw-muted aw-small">{t('Partial offers are flagged separately and are not directly comparable to full-scope quotations.')}</p></div>
        <div className="aw-actions">
          {hasQuotes && <LinkButton href={`/rfqs/${rfqId}/quotations`} icon="formatListBulleted">{t('Submitted Quotations')}</LinkButton>}
          {hasQuotes && <LinkButton href={`/rfqs/${rfqId}/quotation-comparison`} variant="primary" icon="viewList">{t('Open Quotation Comparison')}</LinkButton>}
        </div>
      </header>
      {submitted.status === 'loading' && <Loading label={t('quotations')} />}
      {submitted.status === 'error' && <Failure error={submitted.error} onRetry={submitted.reload} />}
      {submitted.status === 'ready' && !hasQuotes && <Empty title={t('No supplier quotations submitted for this RFQ.')} icon="requestQuote" />}
      {hasQuotes && <QuoteCards quotes={submitted.data.data} comparison={comparison} currency={rfq.currencyCode} />}
    </section>
  </div>
}

function QuoteCards({ quotes, comparison, currency }) {
  const data = comparison.data?.comparison
  return <>
    {comparison.status === 'error' && <p className="aw-muted aw-small">{t('Line pricing is unavailable right now; summaries are shown from the quotation list.')}</p>}
    <ul className="aw-gallery aw-gallery--3" aria-label={t('Submitted quotations')}>{quotes.map(quote => {
      const offer = data?.offers.find(entry => entry.quotationId === quote.quotationId)
      const scope = offer ? offerScope(offer, data.demand) : null
      const total = offer ? offerTotal(offer.items) : null
      const lead = offer ? averageLeadDays(offer.items) : null
      return <li key={quote.quotationId} className={`aw-card aw-quote${scope && !scope.full ? ' aw-quote--partial' : ''}`}>
        <header className="aw-quote__head"><h4><bdi>{quote.supplierName}</bdi></h4>
          {scope ? <Pill tone={scope.full ? 'success' : 'warning'}>{scope.full ? t('Full Scope') : t('Partial Offer')}</Pill> : <Pill tone="neutral">{t('Submitted')}</Pill>}</header>
        <p className="aw-mono aw-small aw-muted">{scope ? t('{quoted} of {total} RFQ lines quoted', { quoted: scope.quotedLines, total: scope.totalLines }) : t('{count} line(s) offered', { count: quote.itemCount })}</p>
        {offer && <ul className="aw-lines">{data.demand.map(line => {
          const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
          return <li key={line.rfqItemId}><span><bdi>{line.materialName}</bdi></span>
            <span className="aw-mono">{item ? `${formatMoney(item.unitPrice, currency, getLocale())} / ${line.unit}` : t('Not quoted')}</span></li>
        })}</ul>}
        <div className="aw-quote__total">
          <p className="aw-label">{scope && !scope.full ? t('Offered total (partial)') : t('Offered total')}</p>
          <p className="aw-mono aw-figure-sm">{total ? formatMoney(total, currency, getLocale()) : '—'}</p>
          <p className="aw-small aw-muted">{lead !== null ? t('Avg. lead {days} days', { days: formatNumber(lead) }) : t('Lead time not stated')} · {offer?.paymentTerms ? <bdi>{offer.paymentTerms}</bdi> : t('Payment terms not stated')}</p>
          <p className="aw-small aw-muted">{t('Submitted')} <Instant value={quote.submittedAt} /></p>
        </div>
        <a className="aw-text-btn" href={`/quotations/${quote.quotationId}`} onClick={followLink}
          aria-label={t('View the quotation from {supplier}', { supplier: quote.supplierName })}>
          <span>{t('View Quotation')}</span><Symbol name="arrowForward" size={16} /></a>
      </li>
    })}</ul>
  </>
}
