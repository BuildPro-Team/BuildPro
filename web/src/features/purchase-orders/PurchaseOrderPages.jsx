import { useCallback, useMemo, useState } from 'react'
import { followLink, navigate, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../rfq-management/rfqApi.js'
import { createPurchaseOrderApi, selectionQuantity } from './purchaseOrderApi.js'
import './purchase-orders.css'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'

const date = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
const link = (href, text) => <a className="project-text-link" href={href} onClick={followLink}>{text}</a>
const time = value => <time dateTime={value}>{date.format(new Date(value))}</time>

export function PurchaseOrderRoute({ auth, supplier, rfqId, orderId }) {
  const api = useMemo(() => createPurchaseOrderApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  if (!(supplier ? canViewSupplierRfqs(user) : canViewBuyerRfqs(user))) {
    return <section className="projects-page"><h1>{t("Purchase order access unavailable")}</h1>{link('/', t('Back to account'))}</section>
  }
  return rfqId ? <ComparisonPage key={rfqId} api={api} rfqId={rfqId} onError={onError} />
    : <OrdersPage key={orderId ?? String(supplier)} api={api} supplier={supplier} orderId={orderId} onError={onError} />
}

function ComparisonPage({ api, rfqId, onError }) {
  const load = useCallback(signal => api.compare(rfqId, signal), [api, rfqId])
  const read = useProjectRead(load, null, onError)
  return <section className="projects-page">
    {link('/rfqs/' + rfqId, t('← Back to RFQ'))}
    <header className="project-page-header"><div><h1>{t("Quotation comparison")}</h1>
      {read.data && <><p><bdi>{read.data.comparison.title}</bdi> · {read.data.comparison.currencyCode}</p><p>{t("Response deadline")}{' '}{time(read.data.comparison.submissionDeadline)}</p></>}</div>
      {link('/purchase-orders', t('Purchase orders'))}
    </header>
    {read.status === 'loading' && <ProjectLoading label={t("comparison")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.data && <Comparison key={read.data.etag} data={read.data} api={api} onReload={read.reload} onDenied={read.fail} />}
  </section>
}

function Comparison({ data, api, onReload, onDenied }) {
  const { comparison, etag } = data
  const { offers, demand, currencyCode } = comparison
  const [quoteId, setQuoteId] = useState(null)
  const [selection, setSelection] = useState(null)
  const write = useProjectWrite()
  const available = new Map(demand.map(row => [row.rfqItemId, row]))
  const offer = offers.find(row => row.quotationId === quoteId)

  async function issue() {
    const result = await write.run(signal => api.issue(comparison.rfqId, { quotationId: quoteId, items: selection }, etag, signal))
    setSelection(null)
    if (result.error && [401, 403, 404].includes(result.error.status)) onDenied(result.error)
    if (result.ok) navigate('/purchase-orders/' + result.value.order.purchaseOrderId)
  }

  if (comparison.rfqStatus !== 'ISSUED') return <ProjectNotice>
    {comparison.rfqStatus === 'CANCELLED' ? t('This RFQ was cancelled. Submitted quotations remain available in its history.') : t('Issue this RFQ to receive and compare offers.')}
  </ProjectNotice>

  return <>
    <div className="project-actions">
      <button type="button" className="auth-secondary" disabled={write.pending} onClick={onReload}>{t("Reload comparison")}</button>
    </div>
    <ProjectNotice error={write.error} />
    {!offers.length && <EmptyState compact variant="search" title={t("No eligible offers are available.")} />}
    <div className="project-panel order-table-scroll bp-scroll-table" tabIndex={0} role="region" aria-label={t("Eligible offers and remaining demand")}>
      <table className="order-table">
        <thead><tr><th scope="col">{t("RFQ lines and demand")}</th>
          {offers.map(row => <th scope="col" key={row.quotationId}>{row.supplierName}</th>)}
        </tr></thead>
        <tbody>
          {demand.map(line => <tr key={line.rfqItemId}>
            <th scope="row">{line.materialName}
              {line.specification && <small>{line.specification}</small>}
              {line.requiredDeliveryDate && <small>{t("Required")}{' '}{line.requiredDeliveryDate}</small>}
              <small>{t('{remaining} of {requested} {unit} remaining', { remaining: line.remainingQuantity, requested: line.requestedQuantity, unit: line.unit })}</small>
            </th>
            {offers.map(row => {
              const item = row.items.find(entry => entry.rfqItemId === line.rfqItemId)
              return <td key={row.quotationId}>{item ? <>
                <strong>{item.unitPrice} {currencyCode}{' '}{t("per")}{' '}{item.unit}</strong>
                <small>{item.offeredQuantity} {item.unit}{' '}{t("offered")}</small>
                <small>{item.estimatedDeliveryDays == null ? t('Delivery estimate unavailable') : t('{days} days estimated', { days: item.estimatedDeliveryDays })}</small>
              </> : t('No offer')}</td>
            })}
          </tr>)}
          {offers.length > 0 && <tr><th scope="row">{t("Payment terms")}</th>
            {offers.map(row => <td key={row.quotationId} className="order-terms">{row.paymentTerms || t('None specified')}</td>)}
          </tr>}
          {comparison.canIssue && offers.length > 0 && <tr><th scope="row">{t("Selection")}</th>
            {offers.map(row => <td key={row.quotationId}><button type="button" className="auth-secondary"
              aria-label={t('Select offer from {name}', { name: row.supplierName })} disabled={write.pending || !row.items.some(item =>
                (selectionQuantity(available.get(item.rfqItemId)?.remainingQuantity) ?? 0n) > 0n)}
              onClick={() => { write.clear(); setQuoteId(row.quotationId) }}>{t("Select offer")}</button></td>)}
          </tr>}
        </tbody>
      </table>
    </div>
    {offer && <SelectionForm key={offer.quotationId} offer={offer} available={available} pending={write.pending}
      currency={currencyCode} onReview={setSelection} onClose={() => { write.clear(); setQuoteId(null) }} />}
    {selection && <ProjectConfirm title={t("Issue this purchase order?")} confirmLabel={t("Confirm issue")} pending={write.pending}
      onCancel={() => setSelection(null)} onConfirm={issue}>
      <p>{t('Issue an order to {supplier} for {count} selected lines in {currency}. The issued order is read-only.', { supplier: offer.supplierName, count: selection.length, currency: currencyCode })}</p>
    </ProjectConfirm>}
  </>
}

function SelectionForm({ offer, available, currency, pending, onReview, onClose }) {
  const [values, setValues] = useState({})
  const [error, setError] = useState('')
  function review(event) {
    event.preventDefault()
    const items = []
    for (const item of offer.items) {
      const orderedQuantity = values[item.quotationItemId]?.trim()
      if (!orderedQuantity) continue
      const ordered = selectionQuantity(orderedQuantity)
      if (ordered == null || ordered <= 0n || ordered > selectionQuantity(item.offeredQuantity) ||
        ordered > selectionQuantity(available.get(item.rfqItemId)?.remainingQuantity)) {
        setError('Enter a positive quantity with up to three decimal places within the offered and remaining quantities.')
        return
      }
      items.push({ quotationItemId: item.quotationItemId, orderedQuantity })
    }
    if (!items.length) { setError('Enter a quantity for at least one line.'); return }
    setError('')
    onReview(items)
  }

  return <form className="project-panel rfq-draft" onSubmit={review}>
    <h2>{t("Order from")}{' '}{offer.supplierName}</h2>
    <p>{t("Leave a quantity blank to skip that line.")}</p>
    {offer.items.map(item => {
      const demand = available.get(item.rfqItemId)
      return <label className="project-field" key={item.quotationItemId}>
        <span>{t("Ordered quantity for")}{' '}{item.materialName}{demand?.specification && ` · ${demand.specification}`}</span>
        <span>{item.unitPrice} {currency}{' '}{t("per")}{' '}{item.unit} · {item.offeredQuantity}{' '}{t("offered ·")}{' '}{demand?.remainingQuantity}{' '}{t("remaining")}</span>
        <input inputMode="decimal" maxLength={19} disabled={pending || !(selectionQuantity(demand?.remainingQuantity) > 0n)}
          value={values[item.quotationItemId] ?? ''}
          onChange={event => setValues({ ...values, [item.quotationItemId]: event.target.value })} />
      </label>
    })}
    {error && <p role="alert">{t(error)}</p>}
    <div className="project-actions">
      <button type="submit" className="auth-primary" disabled={pending}>{t("Review order")}</button>
      <button type="button" className="auth-secondary" onClick={onClose} disabled={pending}>{t("Close selection")}</button>
    </div>
  </form>
}

function OrdersPage({ api, supplier, orderId, onError }) {
  const [page, setPage] = useState(1)
  const load = useCallback(signal => orderId ? api.detail(supplier, orderId, signal) : api.list(supplier, page, signal),
    [api, page, supplier, orderId])
  const read = useProjectRead(load, null, onError)
  const path = (supplier ? '/supplier' : '') + '/purchase-orders'
  const result = read.data
  const order = result?.order
  return <section className="projects-page">
    {orderId && link(path, t('← Back to purchase orders'))}
    <header className="project-page-header"><div><h1>{order?.poNumber ?? (orderId ? t('Purchase order') : t('Purchase orders'))}</h1>
      {order && <p>{order.rfqTitle} · {order.supplierName}{' '}{t("· Issued")}{' '}{time(order.orderedAt)}</p>}</div></header>
    {read.status === 'loading' && <ProjectLoading label={t("purchase orders")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {order && <p>{link(path + '/' + order.purchaseOrderId + '/deliveries', t('Delivery and fulfillment'))}</p>}
    {order && !supplier && <p>{link(newConversationPath('PO', order.purchaseOrderId), t('Start conversation'))}</p>}
    {order && <section className="project-panel">
      <h2>{t("Order lines")}</h2>
      <p className="order-terms">{t("Payment terms ·")}{' '}{result.paymentTerms || t('None specified')}</p>
      <ul className="rfq-list">{result.items.map(item => <li key={item.purchaseOrderItemId}>
        <strong>{item.materialName}</strong>
        {item.specification && <p>{item.specification}</p>}
        <p>{item.orderedQuantity} {item.unit} × {item.unitPrice} {order.currencyCode}{' '}{t("per")}{' '}{item.unit} · {item.lineTotal} {order.currencyCode}</p>
        {item.estimatedDeliveryDays != null && <p>{t('{days} days estimated delivery', { days: item.estimatedDeliveryDays })}</p>}
      </li>)}</ul>
      <p><strong>{t("Total ·")}{' '}{result.total} {order.currencyCode}</strong></p>
    </section>}
    {result && !orderId && <>
      {!result.data.length && <EmptyState title={t("No issued purchase orders.")} />}
      <ul className="rfq-list">{result.data.map(row => <li className="project-panel bp-record" key={row.purchaseOrderId}>
        <span className="bp-record__icon" aria-hidden="true"><Icon name="orders" size={20} /></span>
        {link(path + '/' + row.purchaseOrderId, row.poNumber)}
        <p>{row.rfqTitle} · {row.supplierName} · {row.currencyCode}{' '}{t("· Issued")}{' '}{time(row.orderedAt)}</p>
      </li>)}</ul>
      <ProjectPagination page={result.page} onPage={setPage} label={t("Purchase orders")} />
    </>}
  </section>
}
