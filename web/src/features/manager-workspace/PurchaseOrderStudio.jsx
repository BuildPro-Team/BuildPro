import { useCallback, useState } from 'react'
import { navigate, newConversationPath } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { getLocale, t } from '../../i18n/i18n.js'
import { Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Pager, Pill, ShortId } from './ManagerKit.jsx'
import { derivedFulfillment, formatDecimal, formatMoney } from './managerPresentation.js'
import { fulfillmentLabel, fulfillmentTone } from './managerLabels.js'

const statusLabel = value => value === 'ISSUED' ? 'Issued' : value

function useFulfillment(deliveries, orderId) {
  return useProjectRead(useCallback(signal => deliveries.workspace(false, orderId, signal).then(result => derivedFulfillment(result.data.lines)), [deliveries, orderId]))
}
const Derived = ({ read }) => read.status === 'ready'
  ? <Pill tone={fulfillmentTone[read.data]}>{t('Derived: {state}', { state: t(fulfillmentLabel[read.data]) })}</Pill>
  : read.status === 'error' ? <Pill tone="neutral">{t(fulfillmentLabel.UNKNOWN)}</Pill> : <span className="aw-muted aw-small">{t('Checking fulfillment…')}</span>

/** ARCH-06 · Commercial Document Studio: read-only issued purchase orders with derived fulfillment. */
export function PurchaseOrderStudio({ orders, deliveries, orderId }) {
  const [page, setPage] = useState(1)
  const list = useProjectRead(useCallback(signal => orders.list(false, page, signal), [orders, page]))
  usePageTrail([{ workspace: true }, { label: t('Commercial Document Studio (Purchase Orders)') }])
  const rows = list.data?.data ?? []
  const selected = orderId ?? rows[0]?.purchaseOrderId ?? null
  return <div className="aw-page">
    <TopbarActions><span className="aw-role-chip">{t('Manager · Immutable records')}</span></TopbarActions>
    <section className="aw-banner aw-banner--plain" aria-labelledby="po-title">
      <div className="aw-banner__text"><Eyebrow>{t('Issued Commercial Records')}</Eyebrow>
        <h1 id="po-title" tabIndex={-1}>{t('Purchase Orders')}</h1>
        <p className="aw-lede">{t('Persisted purchase order status is ISSUED. Fulfillment is a separate operational indicator derived from accepted delivery quantities.')}</p></div>
    </section>
    {list.status === 'loading' && <Loading label={t('purchase orders')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.status === 'ready' && !rows.length && !orderId && <Empty title={t('No purchase orders yet.')} message={t('Issued purchase orders for your organization will appear here.')} icon="receiptLong" />}
    {rows.length > 0 && <>
      <ul className="aw-strip" aria-label={t('Purchase orders')}>{rows.map(row => <li key={row.purchaseOrderId}>
        <OrderCard deliveries={deliveries} row={row} active={row.purchaseOrderId === selected} />
      </li>)}</ul>
      <Pager page={list.data.page} onPage={setPage} label={t('Purchase order pagination')} />
    </>}
    {selected && <OrderDocument key={selected} orders={orders} deliveries={deliveries} orderId={selected} />}
  </div>
}

function OrderCard({ deliveries, row, active }) {
  const fulfillment = useFulfillment(deliveries, row.purchaseOrderId)
  return <button type="button" className="aw-strip__card" aria-pressed={active} onClick={() => navigate('/purchase-orders/' + row.purchaseOrderId)}>
    <span className="aw-strip__line"><span className="aw-mono aw-strong"><bdi>{row.poNumber}</bdi></span><Pill tone="primary">{t(statusLabel(row.status))}</Pill></span>
    <span className="aw-strip__title"><bdi>{row.supplierName}</bdi></span>
    <span className="aw-strip__line aw-small"><span className="aw-mono"><Instant value={row.orderedAt} /></span><Derived read={fulfillment} /></span>
  </button>
}

function OrderDocument({ orders, deliveries, orderId }) {
  const read = useProjectRead(useCallback(signal => orders.detail(false, orderId, signal), [orders, orderId]))
  const fulfillment = useFulfillment(deliveries, orderId)
  if (read.status === 'loading') return <Loading label={t('purchase order')} />
  if (read.status === 'error') return <Failure error={read.error} onRetry={read.reload} />
  const { order, items, total, paymentTerms } = read.data
  const locale = getLocale()
  return <article className="aw-paper" aria-labelledby="po-number">
    <header className="aw-paper__letterhead">
      <div>
        <p className="aw-paper__chips"><Pill tone="primary">{t('Persisted: {status}', { status: t(statusLabel(order.status)) })}</Pill><Derived read={fulfillment} /></p>
        <h2 id="po-number" className="aw-paper__title aw-mono"><bdi>{order.poNumber}</bdi></h2>
        <p className="aw-paper__subtitle">{t('Supplier')}: <bdi>{order.supplierName}</bdi></p>
      </div>
      <dl className="aw-paper__meta aw-mono">
        <div><dt>{t('ID')}</dt><dd><ShortId value={order.purchaseOrderId} /></dd></div>
        <div><dt>{t('Ordered')}</dt><dd><Instant value={order.orderedAt} /></dd></div>
        <div><dt>{t('Currency')}</dt><dd>{order.currencyCode}</dd></div>
      </dl>
    </header>
    <dl className="aw-paper__strip">
      <div><dt>{t('Source RFQ')}</dt><dd><bdi>{order.rfqTitle}</bdi></dd></div>
      <div><dt>{t('Payment Terms')}</dt><dd>{paymentTerms ? <bdi>{paymentTerms}</bdi> : t('Not stated')}</dd></div>
      <div><dt>{t('Document Authority')}</dt><dd>{t('Immutable issued record')}</dd></div>
    </dl>
    <div className="aw-table-wrap"><table className="aw-table aw-table--ledger">
      <caption className="sr-only">{t('Itemized material ledger')}</caption>
      <thead><tr><th scope="col">{t('Material & specifications')}</th><th scope="col">{t('Est. delivery')}</th><th scope="col" className="aw-end">{t('Ordered qty')}</th>
        <th scope="col" className="aw-end">{t('Unit price')}</th><th scope="col" className="aw-end">{t('Line total')}</th></tr></thead>
      <tbody>{items.map(line => <tr key={line.purchaseOrderItemId}>
        <td><p className="aw-strong"><bdi>{line.materialName}</bdi></p>{line.specification && <p className="aw-muted aw-small"><bdi>{line.specification}</bdi></p>}</td>
        <td className="aw-mono">{line.estimatedDeliveryDays == null ? '—' : t('{days} days', { days: line.estimatedDeliveryDays })}</td>
        <td className="aw-mono aw-end">{formatDecimal(line.orderedQuantity, { locale })} {line.unit}</td>
        <td className="aw-mono aw-end">{formatMoney(line.unitPrice, order.currencyCode, locale)}</td>
        <td className="aw-mono aw-end aw-strong">{formatMoney(line.lineTotal, order.currencyCode, locale)}</td>
      </tr>)}</tbody>
    </table></div>
    <footer className="aw-paper__total">
      <p className="aw-muted aw-small">{t('Persisted purchase order status remains ISSUED; fulfillment is derived from accepted delivery quantities.')}</p>
      <div><p className="aw-label">{t('Order total ({currency})', { currency: order.currencyCode })}</p><p className="aw-mono aw-figure">{formatMoney(total, order.currencyCode, locale)}</p></div>
    </footer>
    <div className="aw-paper__actions">
      <LinkButton href={`/purchase-orders/${orderId}/deliveries`} icon="localShipping">{t('Order deliveries')}</LinkButton>
      <LinkButton href={newConversationPath('PO', orderId)} icon="chat">{t('Message about this order')}</LinkButton>
    </div>
  </article>
}
