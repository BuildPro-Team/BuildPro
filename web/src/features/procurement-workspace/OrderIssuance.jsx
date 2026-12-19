import { useCallback, useId, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Dialog, Empty, Failure, Instant, LinkButton, Loading, Masthead, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DecimalField, Money, Quantity, StageRail } from './ProcurementKit.jsx'
import { lineAmount, milli, minQuantity, orderSelection, quantityMessages } from './procurementModel.js'

/** PO-08 · Purchase Order Issuance. Totals shown before issue are exact previews; the issued order is the server's. */
export function OrderIssuance({ apis, rfqId, quotationId, onError }) {
  const read = useProjectRead(useCallback(signal => apis.orders.compare(rfqId, signal), [apis.orders, rfqId]), null, onError)
  const [issued, setIssued] = useState(null)
  usePageTrail([{ workspace: true }, { label: t('Quotation Comparison'), href: `/rfqs/${rfqId}/quotation-comparison` }, { label: t('Purchase Order Issuance') }])
  if (issued) return <IssuedOrder order={issued} rfqId={rfqId} />
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('comparison')} /></div>
  if (read.status === 'error') return <div className="aw-page"><LinkButton href={`/rfqs/${rfqId}/quotation-comparison`} icon="arrowBack">{t('Back to comparison')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></div>
  return <Composer key={read.data.etag} data={read.data} rfqId={rfqId} initialQuote={quotationId} apis={apis} onReload={read.reload} onDenied={read.fail} onIssued={setIssued} />
}

function Composer({ data, rfqId, initialQuote, apis, onReload, onDenied, onIssued }) {
  const { comparison, etag } = data
  const { offers, demand, currencyCode } = comparison
  const [quoteId, setQuoteId] = useState(offers.some(offer => offer.quotationId === initialQuote) ? initialQuote : offers.length === 1 ? offers[0].quotationId : '')
  const [values, setValues] = useState({}); const [stage, setStage] = useState(0); const [confirm, setConfirm] = useState(false)
  const write = useProjectWrite(); const offerId = useId()
  const offer = offers.find(row => row.quotationId === quoteId)
  const remaining = Object.fromEntries(demand.map(line => [line.rfqItemId, line.remainingQuantity]))
  const lineInfo = Object.fromEntries(demand.map(line => [line.rfqItemId, line]))
  const selection = offer ? orderSelection(offer, values, remaining) : { items: [], issues: {}, total: null }
  const ready = selection.items.length > 0 && !Object.keys(selection.issues).length
  const locked = !comparison.canIssue || comparison.rfqStatus !== 'ISSUED'

  async function issue() {
    const body = { quotationId: offer.quotationId, items: selection.items.map(({ quotationItemId, orderedQuantity }) => ({ quotationItemId, orderedQuantity })) }
    const result = await write.run(signal => apis.orders.issue(rfqId, body, etag, signal))
    setConfirm(false)
    if (result.ok) onIssued(result.value)
    else if (result.error && [401, 403, 404].includes(result.error.status)) onDenied(result.error)
  }

  return <div className="aw-page">
    <TopbarActions><LinkButton href={`/rfqs/${rfqId}/quotation-comparison`} icon="arrowBack">{t('Back to comparison')}</LinkButton></TopbarActions>
    <Masthead titleId="po-issue-title" eyebrow={t('Commercial commitment')} title={t('Purchase Order Issuance')} wide
      lede={t('Order quantities from one supplier’s submitted offer, within both the offered and the remaining RFQ quantities. One purchase order has one supplier.')}
      badge={<span className="pcw-row__meta"><Pill tone="neutral"><bdi>{comparison.title}</bdi></Pill><Pill tone="neutral" mono>{currencyCode}</Pill></span>} />
    <StageRail label={t('Purchase order stages')} current={stage} onSelect={setStage} stages={[
      { key: 'compose', title: t('Order composition'), hint: offer ? offer.supplierName : t('Choose an offer') },
      { key: 'review', title: t('Review & confirm'), hint: t('{count} lines', { count: selection.items.length }) },
    ]} />
    {locked && <Notice tone="warning">{t('This RFQ is no longer open for purchase orders.')}</Notice>}
    {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending} onClick={onReload}>{t('Reload comparison')}</button>}>{t(write.error.message)}</Notice>}
    {!offers.length ? <Empty title={t('No eligible offers are available.')} icon="requestQuote" /> : <div className="pcw-layout">
      <div className="sw-stack">
        {stage === 0 && <section className="aw-card aw-card--pad" aria-labelledby="po-compose-title">
          <header className="aw-card__header"><div><h2 id="po-compose-title">{t('Order composition')}</h2>
            <p className="aw-small aw-muted">{t('Leave a quantity blank to skip that line. Quantities accept up to three decimal places and are never rounded.')}</p></div></header>
          <div className="aw-field"><label htmlFor={offerId}>{t('Supplier offer')}</label>
            <select id={offerId} value={quoteId} disabled={write.pending} onChange={event => { setQuoteId(event.target.value); setValues({}); write.clear() }}>
              <option value="">{t('Choose an offer')}</option>{offers.map(row => <option key={row.quotationId} value={row.quotationId}>{row.supplierName}</option>)}</select></div>
          {offer && <ul className="pcw-rows">{offer.items.map(item => {
            const line = lineInfo[item.rfqItemId]; const open = (milli(remaining[item.rfqItemId]) ?? 0n) > 0n
            const max = minQuantity(item.offeredQuantity, remaining[item.rfqItemId] ?? '0')
            const issue = selection.issues[item.quotationItemId]
            return <li key={item.quotationItemId} className={`pcw-row${open ? '' : ' pcw-row--muted'}`}>
              <span className="pcw-row__text"><strong><bdi>{item.materialName}</bdi></strong>
                <span className="aw-small"><Money value={item.unitPrice} currency={currencyCode} /> / {item.unit}</span>
                <span className="aw-small aw-muted">{t('Offered')} <Quantity value={item.offeredQuantity} unit={item.unit} /> · {t('Remaining demand')} <Quantity value={remaining[item.rfqItemId] ?? '0'} unit={item.unit} /></span>
                {line?.specification && <span className="aw-small aw-muted"><bdi>{line.specification}</bdi></span>}</span>
              <div className="pcw-row__fields">
                <DecimalField label={t('Ordered quantity for {name}', { name: item.materialName })} value={values[item.quotationItemId] ?? ''} disabled={write.pending || !open || locked}
                  error={issue ? (issue === 'LIMIT' ? 'Enter a quantity within the offered and remaining quantities.' : quantityMessages[issue]) : undefined}
                  hint={open ? t('Up to {max} {unit}', { max, unit: item.unit }) : t('No remaining demand')}
                  onChange={value => { write.clear(); setValues(previous => ({ ...previous, [item.quotationItemId]: value })) }} />
                {open && !locked && <button type="button" className="aw-text-btn" disabled={write.pending} onClick={() => setValues(previous => ({ ...previous, [item.quotationItemId]: max }))}
                  aria-label={t('Order the maximum for {name}', { name: item.materialName })}>{t('Use maximum')}</button>}
              </div>
              <span className="aw-mono aw-small">{lineAmount(values[item.quotationItemId]?.trim(), item.unitPrice) && !issue ? <Money value={lineAmount(values[item.quotationItemId].trim(), item.unitPrice)} currency={currencyCode} /> : '—'}</span>
            </li>
          })}</ul>}
          {offer && <div className="aw-actions"><button type="button" className="aw-btn aw-btn--primary" disabled={!ready || locked} onClick={() => setStage(1)}><span>{t('Review order')}</span><Symbol name="arrowForward" size={16} /></button></div>}
        </section>}
        {stage === 1 && offer && <section className="aw-card aw-card--pad" aria-labelledby="po-review-title">
          <header className="aw-card__header"><div><h2 id="po-review-title">{t('Review & confirm')}</h2>
            <p className="aw-small aw-muted">{t('Check the supplier, quantities and amounts. The issued order is read-only.')}</p></div></header>
          <div className="aw-table-wrap"><table className="pcw-ledger pcw-ledger--stack">
            <thead><tr><th scope="col">{t('Material')}</th><th scope="col" className="pcw-num">{t('Quantity')}</th><th scope="col" className="pcw-num">{t('Unit price')}</th><th scope="col" className="pcw-num">{t('Line amount')}</th></tr></thead>
            <tbody>{selection.items.map(row => { const item = offer.items.find(entry => entry.quotationItemId === row.quotationItemId); return <tr key={row.quotationItemId}>
              <th scope="row"><bdi>{item.materialName}</bdi></th><td className="pcw-num" data-label={t('Quantity')}><Quantity value={row.orderedQuantity} unit={item.unit} /></td>
              <td className="pcw-num" data-label={t('Unit price')}><Money value={item.unitPrice} currency={currencyCode} /></td>
              <td className="pcw-num" data-label={t('Line amount')}><Money value={lineAmount(row.orderedQuantity, item.unitPrice)} currency={currencyCode} /></td></tr> })}</tbody>
            <tfoot><tr><th scope="row" colSpan={3}>{t('Preview total')}</th><td className="pcw-num"><Money value={selection.total} currency={currencyCode} strong /></td></tr></tfoot>
          </table></div>
          <p className="aw-small aw-muted">{t('Payment terms')}: {offer.paymentTerms ? <bdi>{offer.paymentTerms}</bdi> : t('None specified')}</p>
          <div className="aw-actions">
            <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setStage(0)}><Symbol name="arrowBack" size={16} /><span>{t('Edit quantities')}</span></button>
            <button type="button" className="aw-btn aw-btn--accent" disabled={!ready || locked || write.pending} onClick={() => { write.clear(); setConfirm(true) }}><Symbol name="receiptLong" size={16} /><span>{t('Issue purchase order')}</span></button>
          </div>
        </section>}
      </div>
      <aside><section className="pcw-summary" aria-labelledby="po-order-summary">
        <h2 id="po-order-summary">{t('Order summary')}</h2>
        <dl>
          <div><dt>{t('Supplier')}</dt><dd>{offer ? <bdi>{offer.supplierName}</bdi> : '—'}</dd></div>
          <div><dt>{t('Lines')}</dt><dd>{formatNumber(selection.items.length)}</dd></div>
          <div><dt>{t('Currency')}</dt><dd>{currencyCode}</dd></div>
        </dl>
        <p className="aw-label pcw-on-dark">{t('Preview total')}</p>
        <p className="pcw-summary__total">{selection.total ? <Money value={selection.total} currency={currencyCode} /> : '—'}</p>
        <p className="aw-small aw-muted">{t('Exact preview of quantity × unit price. The server calculates the issued totals.')}</p>
      </section></aside>
    </div>}
    {confirm && offer && <Dialog title={t('Issue this purchase order?')} busy={write.pending} onCancel={() => setConfirm(false)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={issue}>{write.pending ? t('Issuing…') : t('Confirm issue')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirm(false)}>{t('Go back')}</button></>}>
      <p>{t('Issue an order to {supplier} for {count} selected lines in {currency}. The issued order is read-only.', { supplier: offer.supplierName, count: selection.items.length, currency: currencyCode })}</p>
      <p className="aw-strong"><Money value={selection.total} currency={currencyCode} /></p>
    </Dialog>}
  </div>
}

function IssuedOrder({ order, rfqId }) {
  const { order: summary, items, total } = order
  return <div className="aw-page">
    <Masthead titleId="po-issued-title" eyebrow={t('Purchase order issued')} title={<bdi>{summary.poNumber}</bdi>} wide
      lede={t('The server confirmed this purchase order. Shipments are prepared by the supplier and receipts are confirmed on site.')}
      badge={<Pill tone="success">{t('Issued')}</Pill>}>
      <div className="aw-actions"><button type="button" className="aw-btn aw-btn--primary" onClick={() => navigate(`/purchase-orders/${summary.purchaseOrderId}`)}><Symbol name="receiptLong" size={16} /><span>{t('Open purchase order')}</span></button>
        <LinkButton href={`/rfqs/${rfqId}/quotation-comparison`} icon="arrowBack">{t('Back to comparison')}</LinkButton></div>
    </Masthead>
    <Notice tone="success"><bdi>{summary.supplierName}</bdi> · {t('Issued')} <Instant value={summary.orderedAt} /></Notice>
    <section className="aw-card aw-card--pad" aria-labelledby="po-issued-lines"><h2 id="po-issued-lines">{t('Order lines')}</h2>
      <div className="aw-table-wrap"><table className="pcw-ledger pcw-ledger--stack">
        <thead><tr><th scope="col">{t('Material')}</th><th scope="col" className="pcw-num">{t('Quantity')}</th><th scope="col" className="pcw-num">{t('Unit price')}</th><th scope="col" className="pcw-num">{t('Line total')}</th></tr></thead>
        <tbody>{items.map(item => <tr key={item.purchaseOrderItemId}><th scope="row"><bdi>{item.materialName}</bdi></th>
          <td className="pcw-num" data-label={t('Quantity')}><Quantity value={item.orderedQuantity} unit={item.unit} /></td>
          <td className="pcw-num" data-label={t('Unit price')}><Money value={item.unitPrice} currency={summary.currencyCode} /></td>
          <td className="pcw-num" data-label={t('Line total')}><Money value={item.lineTotal} currency={summary.currencyCode} /></td></tr>)}</tbody>
        <tfoot><tr><th scope="row" colSpan={3}>{t('Total')}</th><td className="pcw-num"><Money value={total} currency={summary.currencyCode} strong /></td></tr></tfoot>
      </table></div>
    </section>
  </div>
}
