import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, getLocale, t } from '../../i18n/i18n.js'
import { Avatar, Day, Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Notice, Pager, Pill } from './ManagerKit.jsx'
import { averageLeadDays, compareDecimal, formatDecimal, formatMoney, lineCoverage, multiplyDecimal, offerScope, offerTotal, percentOf } from './managerPresentation.js'
import { rfqLabel, rfqTone } from './managerLabels.js'

const coverageTone = { full: 'success', partial: 'warning', none: 'neutral' }
const coverageLabel = { full: 'Full quantity', partial: 'Partial quantity', none: 'No offer' }
const rfqTrail = (rfq, label) => [{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
  ...(rfq ? [{ label: t('RFQ Monitoring'), href: `/projects/${rfq.projectId}/rfqs` }] : []), { label }]

/** SIGNATURE-06 · Submitted Quotations for one RFQ (read-only commercial review). */
export function SubmittedQuotations({ quotations, orders, rfqs, rfqId }) {
  const [page, setPage] = useState(1)
  const list = useProjectRead(useCallback(signal => quotations.buyerList(rfqId, page, signal), [quotations, rfqId, page]))
  const rfq = useProjectRead(useCallback(signal => rfqs.buyerDetail(rfqId, signal).then(value => value.rfq), [rfqs, rfqId]))
  const comparison = useProjectRead(useCallback(signal => orders.compare(rfqId, signal).then(value => value.comparison), [orders, rfqId]))
  usePageTrail(rfqTrail(rfq.data, t('Submitted Quotations')))
  const data = list.data
  return <div className="aw-page">
    <TopbarActions><Pill tone="neutral">{t('Read-only commercial review')}</Pill>
      <LinkButton href={`/rfqs/${rfqId}/quotation-comparison`} variant="primary" icon="viewList">{t('Open Quotation Comparison')}</LinkButton></TopbarActions>
    {list.status === 'loading' && <Loading label={t('quotations')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {data && <>
      <section className="aw-banner aw-banner--plain aw-banner--figure" aria-labelledby="quotes-title">
        <div className="aw-banner__text"><Eyebrow>{t('Commercial Proposal Gallery')}</Eyebrow>
          <h1 id="quotes-title" tabIndex={-1}>{t('Submitted Quotations')}</h1>
          <p className="aw-meta-row"><Pill tone={rfqTone[data.rfqStatus] ?? 'neutral'}>{t(rfqLabel[data.rfqStatus] ?? data.rfqStatus)}</Pill><span className="aw-strong"><bdi>{data.title}</bdi></span>
            {rfq.data && <span className="aw-mono aw-muted">{t('{count} requested items', { count: rfq.data.items.length })}</span>}<span className="aw-mono aw-muted">{data.currencyCode}</span></p></div>
        <div className="aw-banner__figure"><p className="aw-mono aw-figure">{formatNumber(data.page.totalItems)}</p><p className="aw-label">{t('Supplier proposals')}</p></div>
      </section>
      {data.data.length ? <section aria-label={t('Submitted supplier proposals')}>
        <p className="aw-section-head aw-small aw-muted"><span className="aw-label">{t('Received proposals · ordered by submission date')}</span><span>{t('Open any proposal to inspect line pricing and terms')}</span></p>
        <ul className="aw-proposals">{data.data.map(quote => {
          const offer = comparison.data?.offers.find(entry => entry.quotationId === quote.quotationId)
          const scope = offer ? offerScope(offer, comparison.data.demand) : null
          const totalLines = rfq.data?.items.length
          return <li key={quote.quotationId} className="aw-proposal">
            <Avatar name={quote.supplierName} tone="soft" size="lg" />
            <div className="aw-grow"><div className="aw-proposal__line"><h2 className="aw-proposal__name"><bdi>{quote.supplierName}</bdi></h2>
              {scope ? <Pill tone={scope.full ? 'success' : 'warning'}>{scope.full ? t('Full scope') : t('Partial scope')}</Pill> : <Pill tone="neutral">{t('Submitted')}</Pill>}</div>
              <p className="aw-small aw-muted"><Symbol name="event" size={14} /> {t('Submitted')} <Instant value={quote.submittedAt} /> · {totalLines ? t('{quoted} of {total} RFQ items offered', { quoted: quote.itemCount, total: totalLines }) : t('{count} line(s) offered', { count: quote.itemCount })}</p></div>
            <div className="aw-actions">
              <LinkButton href={`/quotations/${quote.quotationId}`} icon="receiptLong" label={t('View the quotation from {supplier}', { supplier: quote.supplierName })}>{t('View Quotation')}</LinkButton>
            </div>
          </li>
        })}</ul>
        <Pager page={data.page} onPage={setPage} label={t('Quotation pagination')} />
      </section> : <Empty title={t('No supplier quotations submitted for this RFQ.')} icon="requestQuote" />}
      <Notice>{t('Summary rows intentionally withhold unit pricing and payment terms so proposals are evaluated inside the full Quotation Details document or the side-by-side Quotation Comparison. Supplier selection and purchase order issuance are performed by Procurement.')}</Notice>
    </>}
  </div>
}

/** SIGNATURE-07 · Quotation Details: the supplier's proposal as a read-only commercial document. */
export function QuotationDetails({ quotations, rfqs, quotationId }) {
  const read = useProjectRead(useCallback(signal => quotations.buyerDetail(quotationId, signal), [quotations, quotationId]))
  const rfqId = read.data?.rfqId
  const rfq = useProjectRead(useCallback(signal => rfqId ? rfqs.buyerDetail(rfqId, signal).then(value => value.rfq) : Promise.resolve(null), [rfqs, rfqId]))
  usePageTrail(rfqTrail(rfq.data, read.data?.supplierName ?? t('Quotation Details')))
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('quotation')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={read.error} onRetry={read.reload} /></div>
  const quote = read.data; const locale = getLocale()
  const total = offerTotal(quote.items)
  const requested = rfq.data?.items ?? null
  const quoted = requested ? requested.filter(line => quote.items.some(item => item.rfqItemId === line.rfqItemId)).length : null
  const partial = requested ? quoted < requested.length || quote.items.some(item => {
    const line = requested.find(entry => entry.rfqItemId === item.rfqItemId)
    return line && compareDecimal(item.offeredQuantity, line.requestedQuantity) < 0
  }) : null
  return <div className="aw-page aw-page--reading">
    <TopbarActions><a className="aw-btn aw-btn--ghost aw-btn--topbar" href={`/rfqs/${quote.rfqId}/quotations`} onClick={followLink}><Symbol name="arrowBack" size={16} /><span>{t('Submitted Quotations')}</span></a>
      <LinkButton href={`/rfqs/${quote.rfqId}/quotation-comparison`} variant="primary" icon="viewList">{t('Compare All Offers')}</LinkButton></TopbarActions>
    <article className="aw-paper" aria-labelledby="quote-title">
      <header className="aw-paper__letterhead">
        <div><Eyebrow>{t('Commercial Quotation Document')}</Eyebrow>
          <p className="aw-paper__chips"><Pill tone={rfqTone[quote.rfqStatus] ?? 'neutral'}>{t('RFQ')} · {t(rfqLabel[quote.rfqStatus] ?? quote.rfqStatus)}</Pill><Pill tone="success">{t('Submitted')}</Pill>
            {partial !== null && <Pill tone={partial ? 'warning' : 'success'}>{partial ? t('Partial coverage') : t('Full scope')}</Pill>}</p>
          <h1 id="quote-title" className="aw-paper__title" tabIndex={-1}><bdi>{quote.supplierName}</bdi></h1>
          <p className="aw-paper__subtitle">{t('Proposal for {title}', { title: quote.title })}</p>
          <p className="aw-mono aw-small aw-muted">{t('Submitted')} <Instant value={quote.submittedAt} /></p></div>
        <div className="aw-paper__figure"><p className="aw-label">{partial ? t('Offered total (partial)') : t('Offered total')}</p>
          <p className="aw-mono aw-figure">{total ? formatMoney(total, quote.currencyCode, locale) : '—'}</p>
          <p className="aw-small aw-muted">{quoted !== null ? t('{quoted} of {total} items quoted', { quoted, total: requested.length }) : t('{count} line(s) offered', { count: quote.items.length })}</p></div>
      </header>
      <dl className="aw-paper__strip aw-paper__strip--2">
        <div><dt>{t('Payment Terms')}</dt><dd>{quote.paymentTerms ? <bdi>{quote.paymentTerms}</bdi> : t('Not stated')}</dd></div>
        <div><dt>{t('Currency')}</dt><dd className="aw-mono">{quote.currencyCode}</dd></div>
      </dl>
      <section aria-labelledby="schedule-title">
        <h2 id="schedule-title" className="aw-section-title">{t('Itemized Line Schedule')}</h2>
        <div className="aw-table-wrap"><table className="aw-table aw-table--ledger">
          <caption className="sr-only">{t('Itemized quotation lines')}</caption>
          <thead><tr><th scope="col">{t('Material')}</th><th scope="col" className="aw-end">{t('Requested qty')}</th><th scope="col" className="aw-end">{t('Offered qty')}</th>
            <th scope="col" className="aw-end">{t('Unit price')}</th><th scope="col">{t('Lead time')}</th><th scope="col" className="aw-end">{t('Line total')}</th></tr></thead>
          <tbody>{(requested ?? quote.items.map(item => ({ rfqItemId: item.rfqItemId, materialName: item.materialName, unit: item.unit, requestedQuantity: null }))).map(line => {
            const item = quote.items.find(entry => entry.rfqItemId === line.rfqItemId)
            const coverage = item && line.requestedQuantity ? lineCoverage(item.offeredQuantity, line.requestedQuantity) : item ? null : 'none'
            return <tr key={line.rfqItemId} className={item ? undefined : 'aw-row--muted'}>
              <td><p className="aw-strong"><bdi>{line.materialName}</bdi></p>{coverage && <Pill tone={coverageTone[coverage]}>{t(coverageLabel[coverage])}</Pill>}</td>
              <td className="aw-mono aw-end">{line.requestedQuantity ? `${formatDecimal(line.requestedQuantity, { locale })} ${line.unit}` : '—'}</td>
              <td className="aw-mono aw-end">{item ? `${formatDecimal(item.offeredQuantity, { locale })} ${item.unit}` : t('Not quoted')}</td>
              <td className="aw-mono aw-end">{item ? formatMoney(item.unitPrice, quote.currencyCode, locale) : '—'}</td>
              <td className="aw-mono">{item?.estimatedDeliveryDays == null ? '—' : t('{days} days', { days: item.estimatedDeliveryDays })}</td>
              <td className="aw-mono aw-end aw-strong">{item ? formatMoney(multiplyDecimal(item.offeredQuantity, item.unitPrice), quote.currencyCode, locale) : '—'}</td>
            </tr>
          })}</tbody>
          <tfoot><tr><th scope="row" colSpan={5}>{t('Sum of quoted line totals')}</th><td className="aw-mono aw-end aw-strong">{total ? formatMoney(total, quote.currencyCode, locale) : '—'}</td></tr></tfoot>
        </table></div>
      </section>
      <footer className="aw-disclosure"><Symbol name="taskAlt" size={20} />
        <p>{t('The offered total is calculated strictly from this supplier’s quoted quantities and unit prices (offered quantity × unit price). It does not imply coverage of the remaining RFQ demand; use the Quotation Comparison to verify quantity coverage across suppliers. Supplier notes are not part of the quotation record.')}</p></footer>
    </article>
  </div>
}

/** SIGNATURE-08 · Quotation Comparison: factual side-by-side matrix; partial offers are never ranked as equivalent. */
export function QuotationComparison({ orders, rfqs, rfqId }) {
  const read = useProjectRead(useCallback(signal => orders.compare(rfqId, signal).then(value => value.comparison), [orders, rfqId]))
  const rfq = useProjectRead(useCallback(signal => rfqs.buyerDetail(rfqId, signal).then(value => value.rfq), [rfqs, rfqId]))
  usePageTrail(rfqTrail(rfq.data, t('Quotation Comparison')))
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('quotation comparison')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={read.error} onRetry={read.reload} /></div>
  const { title, currencyCode, demand, offers, submissionDeadline, rfqStatus } = read.data; const locale = getLocale()
  const open = demand.filter(line => compareDecimal(line.remainingQuantity, '0') > 0).length
  const summaries = offers.map(offer => ({ offer, scope: offerScope(offer, demand), total: offerTotal(offer.items), lead: averageLeadDays(offer.items) }))
  return <div className="aw-page">
    <TopbarActions><a className="aw-btn aw-btn--ghost aw-btn--topbar" href={`/rfqs/${rfqId}/quotations`} onClick={followLink}><Symbol name="arrowBack" size={16} /><span>{t('Submitted Quotations')}</span></a>
      <Pill tone="neutral">{t('Read-only commercial analysis')}</Pill></TopbarActions>
    <section className="aw-split aw-split--8-4" aria-labelledby="compare-title">
      <div className="aw-banner aw-banner--plain"><div className="aw-banner__text"><Eyebrow>{t('Executive Commercial Analysis Studio')}</Eyebrow>
        <h1 id="compare-title" tabIndex={-1}>{t('Quotation Comparison')}</h1>
        <p className="aw-lede">{t('Side-by-side unit rates, offered totals and remaining RFQ demand coverage for {title}.', { title })}</p>
        <p className="aw-meta-row"><Pill tone={rfqTone[rfqStatus] ?? 'neutral'}>{t(rfqLabel[rfqStatus] ?? rfqStatus)}</Pill><span className="aw-mono aw-small">{t('Deadline')} <Instant value={submissionDeadline} /></span><span className="aw-mono aw-small">{currencyCode}</span></p></div></div>
      <dl className="aw-stat-panel">
        <div><dt>{t('RFQ lines')}</dt><dd className="aw-mono">{formatNumber(demand.length)}</dd></div>
        <div><dt>{t('Suppliers')}</dt><dd className="aw-mono">{formatNumber(offers.length)}</dd></div>
        <div><dt>{t('Lines with open demand')}</dt><dd className="aw-mono">{t('{open} of {total}', { open, total: demand.length })}</dd></div>
      </dl>
    </section>
    {!offers.length ? <Empty title={t('No submitted offers to compare yet.')} icon="requestQuote" /> : <>
      <ul className="aw-gallery aw-gallery--3" aria-label={t('Supplier summary comparison')}>{summaries.map(({ offer, scope, total, lead }) =>
        <li key={offer.quotationId} className={`aw-card aw-card--pad aw-summary${scope.full ? '' : ' aw-summary--partial'}`}>
          <p className="aw-summary__line"><a className="aw-strong aw-text-link" href={`/quotations/${offer.quotationId}`} onClick={followLink}><bdi>{offer.supplierName}</bdi></a>
            <Pill tone={scope.full ? 'success' : 'warning'}>{t('{quoted}/{total} items', { quoted: scope.quotedLines, total: scope.totalLines })}</Pill></p>
          <p className="aw-label">{scope.full ? t('Offered total') : t('Offered total (partial — not equivalent)')}</p>
          <p className="aw-mono aw-figure-sm">{total ? formatMoney(total, currencyCode, locale) : '—'}</p>
          <p className="aw-small aw-muted">{t('Terms')}: {offer.paymentTerms ? <bdi>{offer.paymentTerms}</bdi> : t('Not stated')} · {lead !== null ? t('Avg. lead {days} days', { days: formatNumber(lead) }) : t('Lead time not stated')}</p>
        </li>)}</ul>
      {summaries.some(entry => !entry.scope.full) && <Notice tone="warning">{t('Partial offers cover fewer lines or smaller quantities. Their totals are shown for reference and are not comparable with full-scope totals.')}</Notice>}
      <section className="aw-card aw-card--pad" aria-labelledby="coverage-title">
        <header className="aw-card__header"><div><h2 id="coverage-title">{t('Quantity Coverage & Unit Rate Spread')}</h2>
          <p className="aw-small aw-muted">{t('How each supplier’s offered quantity compares with the remaining RFQ demand.')}</p></div>
          <ul className="aw-legend"><li><span className="aw-legend__full" />{t('Full coverage')}</li><li><span className="aw-legend__partial" />{t('Partial coverage')}</li><li><span className="aw-legend__none" />{t('No offer')}</li></ul></header>
        <ul className="aw-coverage">{demand.map(line => <li key={line.rfqItemId}>
          <p className="aw-coverage__head"><span className="aw-strong"><bdi>{line.materialName}</bdi></span><span className="aw-mono aw-small">{t('Remaining {quantity} {unit}', { quantity: formatDecimal(line.remainingQuantity, { locale }), unit: line.unit })}</span></p>
          <ul className="aw-coverage__bars">{offers.map(offer => {
            const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
            const coverage = item ? lineCoverage(item.offeredQuantity, line.remainingQuantity) : 'none'
            return <li key={offer.quotationId}><span className="aw-small aw-coverage__who"><bdi>{offer.supplierName}</bdi></span>
              <span className={`aw-meter aw-meter--${coverage}`} role="img" aria-label={item ? t('{supplier} offers {offered} of {remaining} {unit}', { supplier: offer.supplierName, offered: item.offeredQuantity, remaining: line.remainingQuantity, unit: line.unit }) : t('{supplier} did not quote this line', { supplier: offer.supplierName })}>
                <span style={{ inlineSize: item ? `${Math.max(percentOf(item.offeredQuantity, line.remainingQuantity), 2)}%` : '0%' }} /></span>
              <span className="aw-mono aw-small">{item ? formatMoney(item.unitPrice, currencyCode, locale) : t('No offer')}</span></li>
          })}</ul>
        </li>)}</ul>
      </section>
      <section className="aw-card" aria-labelledby="matrix-title">
        <header className="aw-card__header aw-card--pad"><h2 id="matrix-title">{t('Side-by-Side Commercial Matrix')}</h2><span className="aw-small aw-muted">{t('Original and remaining RFQ demand per line')}</span></header>
        <div className="aw-table-wrap aw-matrix"><table className="aw-table">
          <caption className="sr-only">{t('Commercial comparison matrix')}</caption>
          <thead><tr><th scope="col" className="aw-sticky">{t('Requested material & demand')}</th>{offers.map(offer => <th scope="col" key={offer.quotationId}><bdi>{offer.supplierName}</bdi></th>)}</tr></thead>
          <tbody>{demand.map(line => <tr key={line.rfqItemId}>
            <th scope="row" className="aw-sticky"><p className="aw-strong"><bdi>{line.materialName}</bdi></p>
              <p className="aw-mono aw-small aw-muted">{t('Original')}: {formatDecimal(line.requestedQuantity, { locale })} {line.unit} · {t('Remaining')}: {formatDecimal(line.remainingQuantity, { locale })} {line.unit}</p>
              {line.requiredDeliveryDate && <p className="aw-small aw-muted">{t('Needed by')} <Day value={line.requiredDeliveryDate} /></p>}</th>
            {offers.map(offer => {
              const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
              if (!item) return <td key={offer.quotationId} className="aw-cell--none"><Pill tone="neutral">{t('No offer')}</Pill><p className="aw-small aw-muted">{t('Supplier did not quote this line')}</p></td>
              const coverage = lineCoverage(item.offeredQuantity, line.remainingQuantity)
              return <td key={offer.quotationId}>
                <p className="aw-mono aw-strong">{formatMoney(item.unitPrice, currencyCode, locale)} / {line.unit}</p>
                <Pill tone={coverageTone[coverage]}>{t(coverageLabel[coverage])}</Pill>
                <p className="aw-small">{t('Offered')}: <span className="aw-mono">{formatDecimal(item.offeredQuantity, { locale })} {line.unit}</span>{item.estimatedDeliveryDays != null && <> · {t('{days} days lead', { days: item.estimatedDeliveryDays })}</>}</p>
                <p className="aw-small aw-muted">{t('Line')}: <span className="aw-mono">{formatMoney(multiplyDecimal(item.offeredQuantity, item.unitPrice), currencyCode, locale)}</span></p>
              </td>
            })}
          </tr>)}</tbody>
        </table></div>
      </section>
      <p className="aw-small aw-muted">{t('This view does not recommend a supplier. Purchase orders are issued by Procurement Officers.')}</p>
    </>}
  </div>
}
