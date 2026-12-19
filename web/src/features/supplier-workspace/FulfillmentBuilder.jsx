import { useCallback, useId, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Dialog, Empty, Failure, Instant, LinkButton, Loading, Masthead, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DecimalField, Money, Quantity, ShareBar } from '../procurement-workspace/ProcurementKit.jsx'
import { canShip, quantityMessages, share, shipmentLabels, shipmentSelection, shipmentTones } from '../procurement-workspace/procurementModel.js'

/** SU-07 · Order Fulfillment & Shipment Builder. Quantities come from the server's fulfillment view for this order. */
export function FulfillmentBuilder({ apis, orderId, onError }) {
  const read = useProjectRead(useCallback(async signal => {
    const [view, order] = await Promise.all([apis.deliveries.workspace(true, orderId, signal), apis.orders.detail(true, orderId, signal).catch(error => {
      if (signal.aborted || error.status === 401) throw error
      return null
    })])
    return { ...view, order }
  }, [apis.deliveries, apis.orders, orderId]), null, onError)
  usePageTrail([{ workspace: true }, { label: t('Purchase Orders'), href: '/supplier/purchase-orders' }, { label: read.data?.data.order.poNumber ?? t('Purchase order') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('fulfillment')} /></div>
  if (read.status === 'error') return <div className="aw-page"><LinkButton href="/supplier/purchase-orders" icon="arrowBack">{t('Back to purchase orders')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></div>
  return <Composer key={read.data.etag} view={read.data} apis={apis} orderId={orderId} onReload={read.reload} onDenied={read.fail} />
}

function Composer({ view, apis, orderId, onReload, onDenied }) {
  const { data, etag, order: commercial } = view
  const { order, lines, shipments, canCreate } = data
  const [values, setValues] = useState({}); const [date, setDate] = useState(''); const [confirm, setConfirm] = useState(false); const [showErrors, setShowErrors] = useState(false)
  const write = useProjectWrite(); const dateId = useId()
  const selection = shipmentSelection(lines, values)
  const hasIssues = Object.keys(selection.issues).length > 0
  const shippable = lines.filter(canShip)
  const prices = Object.fromEntries((commercial?.items ?? []).map(item => [item.purchaseOrderItemId, item]))

  async function create() {
    const result = await write.run(signal => apis.deliveries.create(orderId, etag, { expectedDeliveryDate: date || null, items: selection.items }, signal))
    setConfirm(false)
    if (result.ok) navigate(`/supplier/deliveries/${result.value.data.shipment.deliveryId}`)
    else if (result.error && [401, 403, 404].includes(result.error.status)) onDenied(result.error)
  }

  return <div className="aw-page">
    <TopbarActions><LinkButton href="/supplier/purchase-orders" icon="arrowBack">{t('Back to purchase orders')}</LinkButton></TopbarActions>
    <Masthead titleId="su-fulfil-title" eyebrow={t('Order fulfillment')} title={<bdi>{order.poNumber}</bdi>} wide
      lede={<><bdi>{order.rfqTitle}</bdi>{commercial && <> · <Instant value={commercial.order.orderedAt} /></>}</>}
      badge={<span className="pcw-row__meta">{commercial && <Pill tone="neutral" mono>{commercial.order.currencyCode}</Pill>}<Pill tone="info">{t('{count} shipments', { count: formatNumber(shipments.length) })}</Pill></span>}>
      {commercial && <p className="aw-small">{t('Order total')} <Money value={commercial.total} currency={commercial.order.currencyCode} strong /></p>}
    </Masthead>
    {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending} onClick={onReload}>{t('Reload order')}</button>}>{t(write.error.message)}</Notice>}
    <section className="aw-card aw-card--pad" aria-labelledby="su-fulfil-summary">
      <header className="aw-card__header"><div><h2 id="su-fulfil-summary">{t('Fulfillment Summary')}</h2>
        <p className="aw-small aw-muted">{t('Ordered, shipped, received on site and accepted quantities as recorded by the server. Available to ship is the server’s remaining shippable amount.')}</p></div></header>
      <div className="aw-table-wrap"><table className="pcw-ledger pcw-ledger--stack">
        <thead><tr><th scope="col">{t('Material')}</th><th scope="col" className="pcw-num">{t('Ordered')}</th><th scope="col" className="pcw-num">{t('Shipped')}</th><th scope="col" className="pcw-num">{t('Received')}</th><th scope="col" className="pcw-num">{t('Accepted')}</th><th scope="col" className="pcw-num">{t('Available to ship')}</th></tr></thead>
        <tbody>{lines.map(line => <tr key={line.purchaseOrderItemId}>
          <th scope="row"><span className="pcw-row__text"><strong><bdi>{line.materialName}</bdi></strong>
            <ShareBar value={share(line.shippedQuantity, line.orderedQuantity)} label={t('{shipped} of {ordered} {unit} shipped', { shipped: line.shippedQuantity, ordered: line.orderedQuantity, unit: line.unit })} /></span></th>
          <td className="pcw-num" data-label={t('Ordered')}><Quantity value={line.orderedQuantity} unit={line.unit} /></td>
          <td className="pcw-num" data-label={t('Shipped')}><Quantity value={line.shippedQuantity} unit={line.unit} /></td>
          <td className="pcw-num" data-label={t('Received')}><Quantity value={line.receivedQuantity} unit={line.unit} /></td>
          <td className="pcw-num" data-label={t('Accepted')}><Quantity value={line.acceptedQuantity} unit={line.unit} /></td>
          <td className="pcw-num" data-label={t('Available to ship')}>{canShip(line) ? <Quantity value={line.availableToShip} unit={line.unit} /> : <Pill tone="success">{t('Nothing left to ship')}</Pill>}</td>
        </tr>)}</tbody></table></div>
    </section>
    <div className="pcw-layout">
      <section className="aw-card aw-card--pad" aria-labelledby="su-dispatch-title">
        <header className="aw-card__header"><div><h2 id="su-dispatch-title">{t('Dispatch Composition')}</h2>
          <p className="aw-small aw-muted">{t('Enter the quantity for each line in this shipment. Leave a line blank to skip it. A new shipment starts as Preparing.')}</p></div></header>
        {!canCreate ? <Notice tone="info">{shippable.length ? t('New shipments are unavailable for this order right now.') : t('Every ordered quantity is already shipped. No new shipment is needed.')}</Notice> : <>
          <ul className="pcw-rows">{lines.map(line => {
            const open = canShip(line); const issue = selection.issues[line.purchaseOrderItemId]
            return <li key={line.purchaseOrderItemId} className={`pcw-row${open ? '' : ' pcw-row--muted'}`}>
              <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto name={line.materialName} sizes="56px" /></span>
                <span className="pcw-row__text"><strong><bdi>{line.materialName}</bdi></strong>
                  <span className="aw-small aw-muted">{open ? <>{t('Available to ship')} <Quantity value={line.availableToShip} unit={line.unit} /></> : t('Nothing left to ship')}</span>
                  {prices[line.purchaseOrderItemId] && <span className="aw-small aw-muted"><Money value={prices[line.purchaseOrderItemId].unitPrice} currency={commercial.order.currencyCode} /> / {line.unit}</span>}</span></span>
              {open && <div className="pcw-row__fields">
                <DecimalField label={t('Ship quantity ({unit})', { unit: line.unit })} value={values[line.purchaseOrderItemId] ?? ''} disabled={write.pending}
                  error={issue && (showErrors || issue === 'LIMIT' || issue === 'FORMAT') ? (issue === 'LIMIT' ? 'This exceeds the quantity available to ship.' : quantityMessages[issue]) : undefined}
                  onChange={value => { write.clear(); setValues(previous => ({ ...previous, [line.purchaseOrderItemId]: value })) }} />
                <button type="button" className="aw-text-btn" disabled={write.pending} onClick={() => setValues(previous => ({ ...previous, [line.purchaseOrderItemId]: line.availableToShip }))}
                  aria-label={t('Ship all available {name}', { name: line.materialName })}>{t('Ship all available')}</button>
              </div>}
            </li>
          })}</ul>
          <div className="aw-field"><label htmlFor={dateId}>{t('Expected delivery date (optional)')}</label>
            <input id={dateId} type="date" value={date} disabled={write.pending} onChange={event => setDate(event.target.value)} /></div>
          <div className="aw-actions"><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending || !selection.items.length || hasIssues}
            onClick={() => { setShowErrors(true); if (!hasIssues && selection.items.length) { write.clear(); setConfirm(true) } }}><Symbol name="localShipping" size={16} /><span>{t('Create shipment')}</span></button></div>
        </>}
      </section>
      <aside><section className="aw-card aw-card--pad" aria-labelledby="su-existing-title">
        <h2 id="su-existing-title">{t('Existing Shipments')}</h2>
        {!shipments.length ? <Empty title={t('No shipments yet.')} icon="localShipping" /> : <ul className="pcw-rows">{shipments.map(row => <li key={row.deliveryId} className="pcw-row">
          <span className="pcw-row__text"><span className="pcw-row__meta"><Pill tone={shipmentTones[row.status]}>{t(shipmentLabels[row.status])}</Pill><span className="aw-mono aw-small">{row.deliveryId.slice(0, 8)}</span></span>
            <span className="aw-small aw-muted">{t('{received} of {total} lines received', { received: row.confirmedCount, total: row.itemCount })}{row.expectedDeliveryDate && <> · {t('Expected')} <Day value={row.expectedDeliveryDate} /></>}</span></span>
          <a className="aw-text-link" href={`/supplier/deliveries/${row.deliveryId}`} onClick={followLink} aria-label={t('Open shipment {id}', { id: row.deliveryId.slice(0, 8) })}>{t('Open')}</a></li>)}</ul>}
      </section></aside>
    </div>
    {confirm && <Dialog title={t('Create this shipment?')} busy={write.pending} onCancel={() => setConfirm(false)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={create}>{write.pending ? t('Saving…') : t('Create shipment')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirm(false)}>{t('Go back')}</button></>}>
      <p>{t('The shipment is created as Preparing with {count} lines. You can set the expected date and dispatch it next.', { count: selection.items.length })}</p>
    </Dialog>}
  </div>
}
