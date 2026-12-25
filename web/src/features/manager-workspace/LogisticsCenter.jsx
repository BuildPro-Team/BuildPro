import { useCallback, useState } from 'react'
import { navigate, newConversationPath } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { getLocale, t } from '../../i18n/i18n.js'
import { Day, Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Pager, Pill, ShortId } from './ManagerKit.jsx'
import { compareDecimal, formatDecimal, percentOf } from './managerPresentation.js'
import { shipmentLabel, shipmentTone } from './managerLabels.js'

const discrepancyLabel = { SHORTAGE: 'Shortage', DAMAGED: 'Damaged', QUALITY: 'Quality issue', EXCESS: 'Excess' }
const stages = ['PREPARING', 'DISPATCHED', 'DELIVERED']

/** ARCH-07 · Logistics Control Center: shipment lifecycle, receipts and material-level fulfillment (monitoring only). */
export function LogisticsCenter({ deliveries, deliveryId }) {
  const [page, setPage] = useState(1)
  const list = useProjectRead(useCallback(signal => deliveries.list(false, page, signal), [deliveries, page]))
  usePageTrail([{ workspace: true }, { label: t('Logistics Control Center') }])
  const rows = list.data?.data ?? []
  const selected = deliveryId ?? rows[0]?.deliveryId ?? null
  return <div className="aw-page">
    <TopbarActions><span className="aw-role-chip">{t('Manager · Monitoring only')}</span></TopbarActions>
    <section className="aw-split aw-split--8-4 aw-logistics-head" aria-labelledby="logistics-title">
      <div className="aw-banner aw-banner--plain">
        <div className="aw-banner__text"><Eyebrow>{t('Logistics & Receipt Oversight')}</Eyebrow>
          <h1 id="logistics-title" tabIndex={-1}>{t('Delivery & Fulfillment')}</h1>
          <p className="aw-lede">{t('Shipment states (Preparing, Dispatched, Delivered) are tracked independently from material-level purchase order fulfillment and receipt discrepancies.')}</p></div>
      </div>
      <figure className="aw-photo"><ArchitecturalImage name="logisticsCampus" decorative sizes="(max-width: 1024px) 100vw, 33vw" />
        <figcaption>{t('Illustrative context')}</figcaption></figure>
    </section>
    {list.status === 'loading' && <Loading label={t('shipments')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.status === 'ready' && !rows.length && !deliveryId && <Empty title={t('No shipments yet.')} message={t('Supplier shipments for your organization’s purchase orders will appear here.')} icon="localShipping" />}
    {rows.length > 0 && <>
      <ul className="aw-strip" aria-label={t('Shipments')}>{rows.map(row => <li key={row.deliveryId}>
        <button type="button" className="aw-strip__card" aria-pressed={row.deliveryId === selected} onClick={() => navigate('/deliveries/' + row.deliveryId)}>
          <span className="aw-strip__line"><ShortId value={row.deliveryId} /><Pill tone={shipmentTone[row.status]}>{t(shipmentLabel[row.status] ?? row.status)}</Pill></span>
          <span className="aw-strip__title"><bdi>{row.order.supplierName}</bdi></span>
          <span className="aw-mono aw-small aw-muted"><bdi>{row.order.poNumber}</bdi> · {t('Expected')} <Day value={row.expectedDeliveryDate} fallback="Not set" /></span>
        </button></li>)}</ul>
      <Pager page={list.data.page} onPage={setPage} label={t('Shipment pagination')} />
    </>}
    {selected && <ShipmentDetail key={selected} deliveries={deliveries} deliveryId={selected} />}
  </div>
}

function ShipmentDetail({ deliveries, deliveryId }) {
  const read = useProjectRead(useCallback(signal => deliveries.detail(false, deliveryId, signal), [deliveries, deliveryId]))
  if (read.status === 'loading') return <Loading label={t('shipment')} />
  if (read.status === 'error') return <Failure error={read.error} onRetry={read.reload} />
  const { shipment, items, fulfillment } = read.data.data
  const reached = stages.indexOf(shipment.status)
  const locale = getLocale()
  const when = { PREPARING: <>{t('Expected')} <Day value={shipment.expectedDeliveryDate} fallback="Not set" /></>,
    DISPATCHED: shipment.dispatchedAt ? <Instant value={shipment.dispatchedAt} /> : t('Not dispatched'),
    DELIVERED: shipment.deliveredAt ? <Instant value={shipment.deliveredAt} /> : t('Pending arrival') }
  return <section className="aw-card aw-card--pad aw-logistics" aria-labelledby="shipment-title">
    <header className="aw-card__header">
      <div><p className="aw-strip__line"><span className="aw-mono aw-strong"><bdi>{shipment.order.poNumber}</bdi></span><Pill tone={shipmentTone[shipment.status]}>{t(shipmentLabel[shipment.status] ?? shipment.status)}</Pill></p>
        <h2 id="shipment-title"><bdi>{shipment.order.rfqTitle}</bdi></h2>
        <p className="aw-muted">{t('Supplier')}: <bdi>{shipment.order.supplierName}</bdi></p></div>
      <div className="aw-receipt-box"><p className="aw-label">{t('Receipt confirmations')}</p>
        <p className="aw-mono aw-figure-sm">{t('{confirmed} of {total} lines confirmed', { confirmed: shipment.confirmedCount, total: shipment.itemCount })}</p></div>
    </header>
    <ol className="aw-timeline" aria-label={t('Shipment lifecycle')}>{stages.map((stage, index) =>
      <li key={stage} className={`aw-timeline__step${index < reached ? ' aw-timeline__step--done' : index === reached ? ' aw-timeline__step--current' : ''}`}
        aria-current={index === reached ? 'step' : undefined}>
        <span className="aw-timeline__dot" aria-hidden="true">{index <= reached ? <Symbol name="checkCircle" size={16} /> : null}</span>
        <p className="aw-label">{index + 1}. {t(shipmentLabel[stage])}</p><p className="aw-mono aw-small">{when[stage]}</p>
        <span className="sr-only">{index < reached ? t('Completed stage') : index === reached ? t('Current stage') : t('Upcoming stage')}</span>
      </li>)}</ol>
    <h3 className="aw-section-title">{t('Material-Level Fulfillment & Discrepancies')}</h3>
    <ul className="aw-fulfillment">{items.map(line => {
      const order = fulfillment.find(row => row.purchaseOrderItemId === line.purchaseOrderItemId)
      const unconfirmed = line.receivedQuantity == null
      const shortReceived = !unconfirmed && compareDecimal(line.receivedQuantity, line.shippedQuantity) < 0
      return <li key={line.deliveryItemId} className="aw-fulfillment__line">
        <div className="aw-fulfillment__head"><div><p className="aw-strong"><bdi>{line.materialName}</bdi></p>
          <p className="aw-muted aw-small">{t('Unit')}: {line.unit}{line.specification ? <> · <bdi>{line.specification}</bdi></> : null}</p></div>
          <div className="aw-badges">{line.discrepancies.length ? line.discrepancies.map((entry, index) =>
            <Pill key={index} tone="error">{t(discrepancyLabel[entry.type] ?? entry.type)} · {formatDecimal(entry.affectedQuantity, { locale })} {line.unit}</Pill>)
            : unconfirmed ? <Pill tone="neutral">{t('Receipt not confirmed')}</Pill> : <Pill tone="success">{t('No receipt discrepancy')}</Pill>}</div></div>
        {order && <div className="aw-meter" role="img" aria-label={t('{accepted} of {ordered} {unit} accepted on the order', { accepted: order.acceptedQuantity, ordered: order.orderedQuantity, unit: line.unit })}>
          <span style={{ inlineSize: `${percentOf(order.acceptedQuantity, order.orderedQuantity)}%` }} /></div>}
        <dl className="aw-qty-grid aw-mono">
          {order && <div><dt>{t('Ordered')}</dt><dd>{formatDecimal(order.orderedQuantity, { locale })}</dd></div>}
          <div><dt>{t('Shipped')}</dt><dd>{formatDecimal(line.shippedQuantity, { locale })}</dd></div>
          <div><dt>{t('Received')}</dt><dd>{unconfirmed ? '—' : formatDecimal(line.receivedQuantity, { locale })}</dd></div>
          <div><dt>{t('Accepted')}</dt><dd>{unconfirmed ? '—' : formatDecimal(line.acceptedQuantity, { locale })}</dd></div>
          {order && <div><dt>{t('Remaining')}</dt><dd>{formatDecimal(order.remainingQuantity, { locale })}</dd></div>}
          {order && <div><dt>{t('Avail. to ship')}</dt><dd>{formatDecimal(order.availableToShip, { locale })}</dd></div>}
        </dl>
        <p className="aw-small aw-muted">{unconfirmed ? t('Awaiting Site Engineer receipt confirmation.')
          : <>{t('Received by {name}', { name: line.receiverName ?? t('a Site Engineer') })} · <Instant value={line.receivedAt} />{shortReceived ? ` · ${t('Received less than shipped.')}` : ''}</>}</p>
        {line.discrepancies.filter(entry => entry.description).map((entry, index) => <p key={index} className="aw-small"><bdi>{entry.description}</bdi></p>)}
      </li>
    })}</ul>
    <div className="aw-paper__actions">
      <LinkButton href={`/purchase-orders/${shipment.order.purchaseOrderId}`} icon="receiptLong">{t('Open purchase order')}</LinkButton>
      <LinkButton href={newConversationPath('DELIVERY', deliveryId)} icon="chat">{t('Message about this delivery')}</LinkButton>
    </div>
  </section>
}
