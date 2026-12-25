import { useCallback } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { averageLeadDays, compareDecimal, offerScope, offerTotal } from '../manager-workspace/managerPresentation.js'
import { Day, Empty, Failure, LinkButton, Loading, Masthead, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DeadlineTag, Money, Quantity, ShareBar } from './ProcurementKit.jsx'
import { milli, rfqLabels, rfqTones, share } from './procurementModel.js'

/** Lowest unit price per RFQ line among the offers that quote it (same RFQ currency and unit; display emphasis only). */
function lowestPrices(offers, demand) {
  return Object.fromEntries(demand.map(line => {
    const prices = offers.map(offer => offer.items.find(item => item.rfqItemId === line.rfqItemId)?.unitPrice).filter(Boolean)
    const low = prices.reduce((best, price) => best === null || compareDecimal(price, best) < 0 ? price : best, null)
    return [line.rfqItemId, prices.length > 1 ? low : null]
  }))
}

/** PO-07 · Quotation Comparison & Selection. Read-only analysis of submitted offers; ordering happens in PO-08. */
export function QuotationSelection({ apis, rfqId, onError }) {
  const read = useProjectRead(useCallback(signal => apis.orders.compare(rfqId, signal), [apis.orders, rfqId]), null, onError)
  const comparison = read.data?.comparison
  usePageTrail([{ workspace: true }, { label: t('RFQ Management'), href: `/rfqs/${rfqId}` }, { label: t('Quotation Comparison') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('comparison')} /></div>
  if (read.status === 'error') return <div className="aw-page"><LinkButton href={`/rfqs/${rfqId}`} icon="arrowBack">{t('Back to RFQ')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></div>
  const { offers, demand, currencyCode } = comparison
  const scopes = Object.fromEntries(offers.map(offer => [offer.quotationId, offerScope(offer, demand)]))
  const totals = Object.fromEntries(offers.map(offer => [offer.quotationId, offerTotal(offer.items)]))
  const lows = lowestPrices(offers, demand)
  const remaining = Object.fromEntries(demand.map(line => [line.rfqItemId, line.remainingQuantity]))
  const orderable = offer => comparison.canIssue && offer.items.some(item => (milli(remaining[item.rfqItemId]) ?? 0n) > 0n)

  return <div className="aw-page">
    <TopbarActions>
      <LinkButton href={`/rfqs/${rfqId}`} icon="arrowBack">{t('Back to RFQ')}</LinkButton>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={read.reload}><Symbol name="refresh" size={16} /><span>{t('Reload comparison')}</span></button>
    </TopbarActions>
    <Masthead titleId="po-compare-title" eyebrow={t('Quotation Comparison & Selection')} title={<bdi>{comparison.title}</bdi>} wide
      lede={t('Submitted offers for this RFQ in its locked currency. Quoted coverage shows what suppliers offered; it is not a purchase or a delivery.')}
      badge={<span className="pcw-row__meta"><Pill tone={rfqTones[comparison.rfqStatus]}>{t(rfqLabels[comparison.rfqStatus] ?? comparison.rfqStatus)}</Pill><Pill tone="neutral" mono>{currencyCode}</Pill></span>}>
      <DeadlineTag deadline={comparison.submissionDeadline} />
    </Masthead>
    {comparison.rfqStatus !== 'ISSUED' && <Notice tone="info">{comparison.rfqStatus === 'CANCELLED' ? t('This RFQ was cancelled. Submitted quotations remain available in its history.') : t('Issue this RFQ to receive and compare offers.')}</Notice>}
    {!offers.length ? <Empty title={t('No eligible offers are available.')} message={t('Submitted quotations appear here once suppliers respond to the issued RFQ.')} icon="requestQuote" /> : <>
      <section aria-labelledby="po-offers-title">
        <header className="aw-section-head"><h2 id="po-offers-title">{t('Supplier Offer Summaries')}</h2>
          <span className="aw-small aw-muted">{t('{count} submitted offers · all amounts in {currency}, no conversion', { count: formatNumber(offers.length), currency: currencyCode })}</span></header>
        <ul className="pcw-offers">{offers.map(offer => {
          const scope = scopes[offer.quotationId]; const lead = averageLeadDays(offer.items)
          return <li key={offer.quotationId}><article className="pcw-offer" aria-labelledby={`offer-${offer.quotationId}`}>
            <header className="aw-card__header"><h3 id={`offer-${offer.quotationId}`}><bdi>{offer.supplierName}</bdi></h3>
              <Pill tone={scope.full ? 'success' : 'warning'}>{scope.full ? t('Full scope') : t('Partial offer')}</Pill></header>
            <div><p className="aw-label">{t('Quoted value (offered quantities)')}</p><p className="pcw-offer__total"><Money value={totals[offer.quotationId]} currency={currencyCode} /></p></div>
            <dl className="aw-facts">
              <div className="aw-kv"><dt>{t('Lines quoted')}</dt><dd className="aw-mono">{t('{quoted} of {total}', { quoted: scope.quotedLines, total: scope.totalLines })}</dd></div>
              <div className="aw-kv"><dt>{t('Average lead time')}</dt><dd className="aw-mono">{lead === null ? t('Not provided') : t('{days} days', { days: lead })}</dd></div>
            </dl>
            <p className="aw-small aw-muted">{t('Payment terms')}: {offer.paymentTerms ? <bdi>{offer.paymentTerms}</bdi> : t('None specified')}</p>
            {orderable(offer) ? <LinkButton href={`/rfqs/${rfqId}/purchase-orders/new/${offer.quotationId}`} variant="primary" icon="receiptLong"
              label={t('Prepare a purchase order from {name}', { name: offer.supplierName })}>{t('Prepare purchase order')}</LinkButton>
              : <p className="aw-small aw-muted">{comparison.canIssue ? t('No remaining demand on the lines this offer quotes.') : t('Purchase orders cannot be issued for this RFQ now.')}</p>}
          </article></li>
        })}</ul>
        <p className="aw-small aw-muted">{t('Quoted values of partial offers cover fewer lines or smaller quantities, so they are not equivalent to full-scope offers.')}</p>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="po-coverage-title">
        <header className="aw-card__header"><div><h2 id="po-coverage-title">{t('Demand Coverage')}</h2>
          <p className="aw-small aw-muted">{t('Offered quantity against the remaining RFQ demand for each line.')}</p></div></header>
        <div className="sw-stack">{demand.map(line => <div key={line.rfqItemId} className="pcw-coverage">
          <div className="pcw-row__text"><strong><bdi>{line.materialName}</bdi></strong>
            <span className="aw-small aw-muted">{t('{remaining} of {requested} {unit} remaining', { remaining: line.remainingQuantity, requested: line.requestedQuantity, unit: line.unit })}</span></div>
          <div className="pcw-coverage__bars">{offers.map(offer => {
            const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
            const value = item ? share(item.offeredQuantity, line.remainingQuantity === '0' ? line.requestedQuantity : line.remainingQuantity) : 0
            return <div key={offer.quotationId} className="pcw-coverage__bar"><span className="aw-small"><bdi>{offer.supplierName}</bdi></span>
              <ShareBar value={value} tone={value >= 100 ? 'success' : 'accent'} label={item ? t('{name} offers {quantity} {unit}', { name: offer.supplierName, quantity: item.offeredQuantity, unit: line.unit }) : t('{name} did not quote this line', { name: offer.supplierName })} />
              <span className="aw-mono aw-small">{item ? `${item.offeredQuantity} ${line.unit}` : t('No offer')}</span></div>
          })}</div>
        </div>)}</div>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="po-pricing-title">
        <header className="aw-card__header"><div><h2 id="po-pricing-title">{t('Per-Line Unit Pricing & Delivery Terms')}</h2>
          <p className="aw-small aw-muted">{t('The lowest unit price on a line is highlighted only when more than one supplier quotes it.')}</p></div></header>
        <div className="aw-table-wrap" tabIndex={0} role="region" aria-label={t('Per-line pricing comparison')}><table className="pcw-ledger">
          <thead><tr><th scope="col">{t('RFQ line')}</th>{offers.map(offer => <th key={offer.quotationId} scope="col"><bdi>{offer.supplierName}</bdi></th>)}</tr></thead>
          <tbody>{demand.map(line => <tr key={line.rfqItemId}>
            <th scope="row"><span className="pcw-row__text"><strong><bdi>{line.materialName}</bdi></strong>
              <span className="aw-small aw-muted"><Quantity value={line.requestedQuantity} unit={line.unit} />{line.requiredDeliveryDate && <> · {t('Required')} <Day value={line.requiredDeliveryDate} /></>}</span>
              {line.specification && <span className="aw-small aw-muted"><bdi>{line.specification}</bdi></span>}</span></th>
            {offers.map(offer => {
              const item = offer.items.find(entry => entry.rfqItemId === line.rfqItemId)
              if (!item) return <td key={offer.quotationId} className="aw-muted">{t('No offer')}</td>
              const best = lows[line.rfqItemId] !== null && compareDecimal(item.unitPrice, lows[line.rfqItemId]) === 0
              return <td key={offer.quotationId}><span className={best ? 'pcw-best' : 'aw-strong'}><Money value={item.unitPrice} currency={currencyCode} /> / {item.unit}</span>
                {best && <span className="sr-only"> ({t('Lowest unit price')})</span>}
                <span className="aw-small aw-muted pcw-block">{t('{quantity} {unit} offered', { quantity: item.offeredQuantity, unit: item.unit })}</span>
                <span className="aw-small aw-muted pcw-block">{item.estimatedDeliveryDays == null ? t('Delivery estimate unavailable') : t('{days} days estimated', { days: item.estimatedDeliveryDays })}</span></td>
            })}
          </tr>)}</tbody></table></div>
      </section>
      <p className="aw-small aw-muted">{t('Selecting an offer does not award or reserve anything. A purchase order is created only when you confirm it in Purchase Order Issuance.')}{' '}
        <a className="aw-text-link" href="/purchase-orders" onClick={followLink}>{t('Issued purchase orders')}</a></p>
    </>}
  </div>
}
