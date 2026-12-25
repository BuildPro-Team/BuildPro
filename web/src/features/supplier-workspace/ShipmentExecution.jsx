import { useCallback, useId, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { deliveryTimeline } from '../delivery-receiving/deliveryTimeline.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { ProcurementImage, IllustrativeLabel } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Dialog, Empty, Failure, Instant, LinkButton, Loading, Masthead, Notice, Pager, Pill } from '../manager-workspace/ManagerKit.jsx'
import { Quantity } from '../procurement-workspace/ProcurementKit.jsx'
import { discrepancyLabels, shipmentLabels, shipmentTones } from '../procurement-workspace/procurementModel.js'

/** SU-08 · Shipment Execution & Delivery Details: shipment navigation, lifecycle actions and read-only site receipts. */
export function ShipmentExecution({ apis, deliveryId, onError }) {
  const [page, setPage] = useState(1)
  const list = useProjectRead(useCallback(signal => apis.deliveries.list(true, page, signal), [apis.deliveries, page]), null, onError)
  usePageTrail([{ workspace: true }, { label: t('Shipments'), href: '/supplier/deliveries' }, ...(deliveryId ? [{ label: t('Shipment details') }] : [])])
  return <div className="aw-page">
    {!deliveryId && <Masthead titleId="su-shipments-title" eyebrow={t('Logistics')} title={t('Shipment Execution')} wide
      lede={t('Prepare, dispatch and deliver shipments for your purchase orders. Site receipt results are recorded by the buyer’s site team.')}
      badge={list.data && <Pill tone="info">{t('{count} shipments', { count: formatNumber(list.data.page.totalItems) })}</Pill>} />}
    <div className="pcw-workspace">
      <div className="sw-stack">
        {deliveryId ? <ShipmentDetail key={deliveryId} apis={apis} deliveryId={deliveryId} onError={onError} onChanged={list.reload} />
          : <figure className="aw-photo aw-photo--tall"><ProcurementImage name="distributionCentre" priority sizes="(max-width: 1100px) 100vw, 60vw" /><figcaption><IllustrativeLabel /></figcaption></figure>}
      </div>
      <aside className="pcw-inspector" aria-labelledby="su-shipment-nav">
        <h2 id="su-shipment-nav">{t('Shipments')}</h2>
        {list.status === 'loading' && <Loading label={t('shipments')} />}
        {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
        {list.data && (list.data.data.length ? <ul className="pcw-rows">{list.data.data.map(row => <li key={row.deliveryId}>
          <a className={`pcw-row sw-row-link${row.deliveryId === deliveryId ? ' pcw-row--selected' : ''}`} href={`/supplier/deliveries/${row.deliveryId}`} onClick={followLink}
            aria-current={row.deliveryId === deliveryId ? 'page' : undefined}>
            <span className="pcw-row__text aw-grow"><span className="pcw-row__meta"><Pill tone={shipmentTones[row.status]}>{t(shipmentLabels[row.status])}</Pill><strong className="aw-mono"><bdi>{row.order.poNumber}</bdi></strong></span>
              <span className="aw-small aw-muted"><bdi>{row.order.rfqTitle}</bdi></span>
              <span className="aw-small aw-muted">{t('{received} of {total} lines received', { received: row.confirmedCount, total: row.itemCount })}</span></span>
            <Symbol name="chevronRight" size={16} /></a></li>)}</ul> : <Empty title={t('No shipments yet.')} icon="localShipping" />)}
        {list.data && <Pager page={list.data.page} onPage={setPage} label={t('Shipment pages')} />}
      </aside>
    </div>
  </div>
}

function ShipmentDetail({ apis, deliveryId, onError, onChanged }) {
  const [confirm, setConfirm] = useState(null); const [date, setDate] = useState(null)
  const write = useProjectWrite(); const dateId = useId()
  const read = useProjectRead(useCallback(signal => apis.deliveries.detail(true, deliveryId, signal), [apis.deliveries, deliveryId]), null, onError)
  if (read.status === 'loading') return <Loading label={t('shipment')} />
  if (read.status === 'error') return <><LinkButton href="/supplier/deliveries" icon="arrowBack">{t('Back to shipments')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></>
  const { data, etag } = read.data
  const { shipment, items } = data
  const steps = deliveryTimeline(shipment) ?? []
  const expected = date ?? shipment.expectedDeliveryDate ?? ''

  async function act(action, body) {
    const result = await write.run(signal => apis.deliveries.logistics(deliveryId, action, etag, body, signal))
    setConfirm(null)
    if (result.ok) { read.replace(result.value); setDate(null); onChanged() }
    else if (result.error && [401, 403, 404].includes(result.error.status)) read.fail(result.error)
  }

  return <>
    <TopbarActions><LinkButton href={`/supplier/purchase-orders/${shipment.order.purchaseOrderId}/deliveries`} icon="receiptLong">{t('Order fulfillment')}</LinkButton></TopbarActions>
    <Masthead titleId="su-shipment-title" eyebrow={t('Shipment')} title={<bdi>{shipment.order.poNumber}</bdi>} wide
      lede={<><bdi>{shipment.order.rfqTitle}</bdi> · <span className="aw-mono">{shipment.deliveryId.slice(0, 8)}</span></>}
      badge={<Pill tone={shipmentTones[shipment.status]}>{t(shipmentLabels[shipment.status])}</Pill>}>
      <div className="aw-actions">
        {data.canDispatch && <button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('dispatch') }}><Symbol name="localShipping" size={16} /><span>{t('Dispatch shipment')}</span></button>}
        {data.canMarkDelivered && <button type="button" className="aw-btn aw-btn--accent" disabled={write.pending} onClick={() => { write.clear(); setConfirm('deliver') }}><Symbol name="checkCircle" size={16} /><span>{t('Mark delivered')}</span></button>}
      </div>
    </Masthead>
    {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending} onClick={() => { write.clear(); read.reload() }}>{t('Reload shipment')}</button>}>{t(write.error.message)}</Notice>}
    <ol className="aw-timeline pcw-timeline" aria-label={t('Shipment lifecycle')}>{steps.map(step => <li key={step.key}
      className={`aw-timeline__step${step.state === 'done' ? ' aw-timeline__step--done' : step.state === 'current' ? ' aw-timeline__step--current' : ''}`} aria-current={step.state === 'current' ? 'step' : undefined}>
      <span className="aw-timeline__dot" aria-hidden="true">{step.state === 'done' && <Symbol name="checkCircle" size={16} />}</span>
      <strong>{t(step.label)}</strong>
      {step.at && <span className="aw-small aw-muted"><Instant value={step.at} /></span>}
      {step.progress && <span className="aw-small aw-muted">{t('{received} of {total} lines received', step.progress)}</span>}
    </li>)}</ol>
    <section className="aw-card aw-card--pad" aria-labelledby="su-expected-title">
      <header className="aw-card__header"><div><h2 id="su-expected-title">{t('Expected delivery date')}</h2>
        <p className="aw-small aw-muted">{t('The expected date can be changed while the shipment is Preparing.')}</p></div>
        <span className="aw-strong"><Day value={shipment.expectedDeliveryDate} fallback="Not set" /></span></header>
      {data.canSetExpectedDate && <div className="aw-inline-form">
        <div className="aw-field"><label htmlFor={dateId}>{t('New expected date')}</label><input id={dateId} type="date" value={expected} disabled={write.pending} onChange={event => setDate(event.target.value)} /></div>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending || expected === (shipment.expectedDeliveryDate ?? '')} onClick={() => act('expected-date', { expectedDeliveryDate: expected || null })}>{t('Save date')}</button>
        {shipment.expectedDeliveryDate && <button type="button" className="aw-text-btn" disabled={write.pending} onClick={() => act('expected-date', { expectedDeliveryDate: null })}>{t('Clear date')}</button>}
      </div>}
    </section>
    <section className="aw-card aw-card--pad" aria-labelledby="su-lines-title">
      <header className="aw-card__header"><div><h2 id="su-lines-title">{t('Shipment Material Lines & Site Receipt Results')}</h2>
        <p className="aw-small aw-muted">{t('Receipt results are confirmed by the buyer’s site team and are read-only here.')}</p></div></header>
      <ul className="pcw-rows">{items.map(item => <li key={item.deliveryItemId} className="pcw-row">
        <span className="pcw-row__text aw-grow"><strong><bdi>{item.materialName}</bdi></strong>
          {item.specification && <span className="aw-small aw-muted"><bdi>{item.specification}</bdi></span>}
          <span className="aw-small">{t('Shipped')} <Quantity value={item.shippedQuantity} unit={item.unit} /></span></span>
        {item.receivedAt ? <span className="pcw-row__text">
          <span className="pcw-row__meta"><Pill tone="success">{t('Receipt confirmed')}</Pill><span className="aw-small aw-muted"><Instant value={item.receivedAt} />{item.receiverName && <> · <bdi>{item.receiverName}</bdi></>}</span></span>
          <span className="aw-small">{t('Received')} <Quantity value={item.receivedQuantity} unit={item.unit} /> · {t('Accepted')} <Quantity value={item.acceptedQuantity} unit={item.unit} /></span>
          {item.discrepancies.length > 0 && <ul className="aw-list">{item.discrepancies.map(problem => <li key={problem.type} className="aw-small">
            <Pill tone="warning">{t(discrepancyLabels[problem.type] ?? problem.type)}</Pill> <Quantity value={problem.affectedQuantity} unit={item.unit} />{problem.description && <> · <bdi>{problem.description}</bdi></>}</li>)}</ul>}
        </span> : <Pill tone="neutral">{shipment.status === 'DELIVERED' ? t('Awaiting site receipt') : t('Not yet delivered')}</Pill>}
      </li>)}</ul>
    </section>
    {confirm && <Dialog title={confirm === 'dispatch' ? t('Dispatch this shipment?') : t('Mark shipment delivered?')} busy={write.pending} onCancel={() => setConfirm(null)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={() => act(confirm)}>{write.pending ? t('Saving…') : confirm === 'dispatch' ? t('Confirm dispatch') : t('Confirm arrival')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirm(null)}>{t('Go back')}</button></>}>
      <p>{confirm === 'dispatch' ? t('Dispatching records the departure time. Shipment lines and the expected date can no longer be changed.') : t('Marking the shipment delivered makes its lines available for site receipt by the buyer.')}</p>
    </Dialog>}
  </>
}
