import { useCallback, useId, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { getLocale, t } from '../../i18n/i18n.js'
import { Dialog, Eyebrow, Failure, Instant, LinkButton, Loading, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { shipmentLabel, shipmentTone } from '../manager-workspace/managerLabels.js'
import { formatDecimal, percentOf } from '../manager-workspace/managerPresentation.js'
import { evaluateReceipt, manualDiscrepancyTypes } from './siteModel.js'
import { IllustrativeTag, MaterialVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const discrepancyLabel = { SHORTAGE: 'Shortage', EXCESS: 'Excess', DAMAGED: 'Damaged', INCORRECT: 'Incorrect material', QUALITY: 'Quality issue', REJECTED: 'Rejected' }
const stale = error => [409, 412, 428].includes(error?.status)
const blank = () => ({ received: '', accepted: '', manual: [] })

/** SE-08 · Material Receiving & Inspection. Confirmed receipts come back from the server and are immutable. */
export function ReceivingInspectionPage({ deliveries, deliveryId }) {
  const read = useProjectRead(useCallback(signal => deliveries.detail(false, deliveryId, signal), [deliveries, deliveryId]))
  const [selected, setSelected] = useState(null); const [inputs, setInputs] = useState({})
  const [confirming, setConfirming] = useState(false); const [notice, setNotice] = useState(null)
  const write = useProjectWrite()
  const view = read.data?.data
  usePageTrail([{ label: t('Site Receiving'), href: '/deliveries' }, { label: view?.shipment.order.poNumber ?? t('Shipment') }, { label: t('Inspection Studio') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('shipment')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={read.error} onRetry={read.reload} /></div>

  const { shipment, items, fulfillment, canReceive } = view
  const delivered = shipment.status === 'DELIVERED'
  const active = items.find(item => item.deliveryItemId === selected) ?? items.find(item => !item.receivedAt) ?? items[0]
  const order = fulfillment.find(row => row.purchaseOrderItemId === active?.purchaseOrderItemId)
  const input = inputs[active?.deliveryItemId] ?? blank()
  const setInput = change => setInputs(value => ({ ...value, [active.deliveryItemId]: { ...input, ...change } }))
  const receivable = canReceive && delivered && active && !active.receivedAt
  const evaluation = receivable && order ? evaluateReceipt({ shipped: active.shippedQuantity, remaining: order.remainingQuantity, received: input.received, accepted: input.accepted, manual: input.manual }) : null
  const locale = getLocale()
  const qty = value => value == null ? '—' : formatDecimal(value, { locale })

  async function confirm() {
    const body = { receivedQuantity: input.received.trim(), acceptedQuantity: input.accepted.trim(),
      discrepancies: input.manual.map(entry => ({ type: entry.type, affectedQuantity: entry.quantity.trim(), description: entry.description.trim() || null })) }
    const result = await write.run(signal => deliveries.receive(deliveryId, active.deliveryItemId, read.data.etag, body, signal))
    setConfirming(false)
    if (result.ok) {
      read.replace(result.value)
      setInputs(value => { const next = { ...value }; delete next[active.deliveryItemId]; return next })
      setNotice({ tone: 'success', text: t('Receipt confirmed and locked for {material}.', { material: active.materialName }) })
    } else if (stale(result.error)) {
      try { read.replace(await deliveries.detail(false, deliveryId)) } catch { /* the error notice already explains */ }
      setNotice({ tone: 'warning', text: t('The shipment changed before your confirmation. The latest state is loaded and your entries are kept; review them before confirming again.') })
    } else if ([403, 404].includes(result.error?.status)) read.fail(result.error)
  }

  return <div className="aw-page">
    <TopbarActions><Pill tone={shipmentTone[shipment.status]}>{t(shipmentLabel[shipment.status] ?? shipment.status)}{shipment.deliveredAt ? ' · ' : ''}{shipment.deliveredAt && <Instant value={shipment.deliveredAt} />}</Pill>
      <LinkButton href="/deliveries" icon="arrowBack">{t('Site Receiving')}</LinkButton></TopbarActions>
    <section className="aw-banner aw-banner--plain" aria-labelledby="inspection-title">
      <div className="aw-banner__text"><Eyebrow>{t('Precision Engineering Inspection Studio')}</Eyebrow>
        <h1 id="inspection-title" tabIndex={-1}>{t('Material Receiving & Inspection')}</h1>
        <p className="aw-meta-row"><span className="aw-mono aw-strong"><bdi>{shipment.order.poNumber}</bdi></span><span>·</span><strong><bdi>{shipment.order.supplierName}</bdi></strong><span>·</span><bdi>{shipment.order.rfqTitle}</bdi></p></div>
    </section>
    {notice && <Notice tone={notice.tone}>{notice.text}</Notice>}
    {!delivered && <Notice tone="warning">{t('This shipment has not been marked delivered yet, so receipt cannot be confirmed.')}</Notice>}
    {delivered && !canReceive && <Notice>{t('Only the Site Engineer assigned to this Project can confirm receipts. You have read-only access.')}</Notice>}
    <div className="sw-inspection">
      <section className="aw-card aw-card--pad sw-navigator" aria-labelledby="lines-nav-title">
        <h2 id="lines-nav-title">{t('Shipment lines ({count})', { count: items.length })}</h2>
        <ul className="sw-nav-list">{items.map(item => <li key={item.deliveryItemId}>
          <button type="button" className="sw-nav-item" aria-current={item.deliveryItemId === active?.deliveryItemId ? 'true' : undefined} onClick={() => { setSelected(item.deliveryItemId); setNotice(null) }}>
            <span className="aw-strong aw-block"><bdi>{item.materialName}</bdi></span>
            <span className="aw-mono aw-small aw-muted">{t('Shipped {quantity} {unit}', { quantity: qty(item.shippedQuantity), unit: item.unit })}</span>
            {item.receivedAt ? <Pill tone="success">{t('Confirmed')}</Pill> : <Pill tone={delivered ? 'warning' : 'neutral'}>{t('Pending')}</Pill>}
          </button></li>)}</ul>
      </section>
      {active && <section className="aw-card sw-canvas" aria-labelledby="canvas-title">
        <div className="sw-canvas__head"><div className="sw-canvas__mediawrap"><MaterialVisual name={active.materialName} className="sw-canvas__media" sizes="(max-width: 1100px) 100vw, 40vw" /><IllustrativeTag /></div>
          <div className="aw-card--pad"><p className="aw-label">{t('Material')}</p><h2 id="canvas-title"><bdi>{active.materialName}</bdi></h2>
            {active.specification && <p className="aw-small aw-muted"><bdi>{active.specification}</bdi></p>}
            <dl className="aw-qty-grid aw-mono">
              <div><dt>{t('Shipped')}</dt><dd>{qty(active.shippedQuantity)}</dd></div>
              {order && <div><dt>{t('Ordered')}</dt><dd>{qty(order.orderedQuantity)}</dd></div>}
              {order && <div><dt>{t('Accepted on order')}</dt><dd>{qty(order.acceptedQuantity)}</dd></div>}
              {order && <div><dt>{t('Remaining order')}</dt><dd>{qty(order.remainingQuantity)}</dd></div>}
            </dl><p className="aw-small aw-muted">{t('Unit')}: {active.unit}</p></div></div>
        <div className="aw-card--pad sw-canvas__body">
          {active.receivedAt ? <ConfirmedReceipt item={active} qty={qty} />
            : !receivable ? <p className="aw-muted">{t('No receipt has been confirmed for this line.')}</p>
            : !order ? <Notice tone="error">{t('The purchase order line for this shipment line could not be found. Reload the shipment.')}</Notice>
            : <ReceiptEditor item={active} order={order} input={input} setInput={setInput} evaluation={evaluation} pending={write.pending} qty={qty} />}
        </div>
      </section>}
      {receivable && order && evaluation && <aside className="aw-card aw-card--pad sw-review" aria-labelledby="review-title">
        <h2 id="review-title">{t('Receipt Review')}</h2>
        <dl className="sw-review__list aw-mono">
          <div><dt>{t('Received')}</dt><dd>{input.received.trim() || '—'}</dd></div>
          <div><dt>{t('Accepted')}</dt><dd>{input.accepted.trim() || '—'}</dd></div>
          <div><dt>{t('Accept up to')}</dt><dd>{qty(evaluation.acceptCap)}</dd></div>
          <div><dt>{t('Unaccepted to explain')}</dt><dd>{qty(evaluation.unaccepted)}</dd></div>
          <div><dt>{t('Explained by discrepancies')}</dt><dd>{qty(evaluation.manualTotal)}</dd></div>
          {evaluation.shortage && <div className="sw-review--warn"><dt>{t('Automatic shortage')}</dt><dd>{qty(evaluation.shortage)}</dd></div>}
          {evaluation.excess && <div className="sw-review--warn"><dt>{t('Automatic excess')}</dt><dd>{qty(evaluation.excess)}</dd></div>}
        </dl>
        {evaluation.errors.length > 0 && <ul className="sw-errors" aria-live="polite">{evaluation.errors.map(error => <li key={error}>{t(error)}</li>)}</ul>}
        {write.error && !stale(write.error) && <Notice tone="error">{t(write.error.message)}</Notice>}
        <button type="button" className="aw-btn aw-btn--primary aw-btn--block" disabled={!evaluation.ready || write.pending} onClick={() => { write.clear(); setConfirming(true) }}>{t('Review & Confirm Receipt')}</button>
      </aside>}
    </div>
    {confirming && active && <Dialog title={t('Confirm physical receipt')} busy={write.pending} onCancel={() => setConfirming(false)} actions={<>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setConfirming(false)} disabled={write.pending}>{t('Cancel')}</button>
      <button type="button" className="aw-btn aw-btn--primary" onClick={confirm} disabled={write.pending}>{write.pending ? t('Confirming…') : t('Confirm Receipt')}</button></>}>
      <p><strong><bdi>{active.materialName}</bdi></strong></p>
      <p>{t('Received {received} and accepted {accepted} {unit}.', { received: input.received.trim(), accepted: input.accepted.trim(), unit: active.unit })}</p>
      <p>{t('Once confirmed, this receipt and its discrepancies cannot be changed.')}</p>
    </Dialog>}
  </div>
}

function ReceiptEditor({ item, order, input, setInput, evaluation, pending, qty }) {
  const id = useId()
  const used = new Set(input.manual.map(entry => entry.type))
  const available = manualDiscrepancyTypes.filter(type => !used.has(type))
  const shipped = item.shippedQuantity
  const scaleOf = value => evaluation && value ? Math.min(100, percentOf(value, shipped)) : 0
  const editEntry = (index, change) => setInput({ manual: input.manual.map((entry, position) => position === index ? { ...entry, ...change } : entry) })
  return <div className="sw-editor">
    <div className="aw-form__row">
      <div className="aw-field"><label htmlFor={id + '-received'}>{t('Physically received ({unit})', { unit: item.unit })}</label>
        <input id={id + '-received'} inputMode="decimal" maxLength={19} value={input.received} disabled={pending} onChange={event => setInput({ received: event.target.value })} /></div>
      <div className="aw-field"><label htmlFor={id + '-accepted'}>{t('Accepted ({unit})', { unit: item.unit })}</label>
        <input id={id + '-accepted'} inputMode="decimal" maxLength={19} value={input.accepted} disabled={pending} aria-describedby={id + '-cap'} onChange={event => setInput({ accepted: event.target.value })} />
        <p className="aw-hint" id={id + '-cap'}>{t('Up to 3 decimals. Acceptance cannot exceed what was received, shipped or still remains on the order ({remaining}).', { remaining: qty(order.remainingQuantity) })}</p></div>
    </div>
    <div className="sw-reconcile" role="img" aria-label={t('Received {received} and accepted {accepted} of {shipped} shipped', { received: input.received || '0', accepted: input.accepted || '0', shipped })}>
      {[['Shipped', shipped, 'neutral'], ['Received', input.received, 'accent'], ['Accepted', input.accepted, 'success']].map(([label, value, tone]) =>
        <div key={label} className="sw-reconcile__row"><span className="aw-small">{t(label)}</span><span className={`sw-reconcile__bar sw-reconcile__bar--${tone}`}><span style={{ inlineSize: `${label === 'Shipped' ? 100 : scaleOf(value?.trim?.() ?? value)}%` }} /></span><span className="aw-mono aw-small">{value?.trim?.() || '—'}</span></div>)}
    </div>
    <fieldset className="sw-discrepancies" disabled={pending}>
      <legend>{t('Manual discrepancies for the unaccepted portion')}</legend>
      <p className="aw-small aw-muted">{t('Shortage and excess against the shipped quantity are recorded automatically by the server.')}</p>
      {input.manual.map((entry, index) => <div key={entry.type} className="sw-discrepancy">
        <span className="aw-strong">{t(discrepancyLabel[entry.type])}</span>
        <div className="aw-field"><label htmlFor={`${id}-${entry.type}-qty`}>{t('Affected quantity')}</label>
          <input id={`${id}-${entry.type}-qty`} inputMode="decimal" maxLength={19} value={entry.quantity} onChange={event => editEntry(index, { quantity: event.target.value })} /></div>
        <div className="aw-field"><label htmlFor={`${id}-${entry.type}-note`}>{t('Note (optional)')}</label>
          <input id={`${id}-${entry.type}-note`} maxLength={2000} value={entry.description} onChange={event => editEntry(index, { description: event.target.value })} /></div>
        <button type="button" className="aw-icon-btn" onClick={() => setInput({ manual: input.manual.filter((_, position) => position !== index) })} aria-label={t('Remove {type} discrepancy', { type: t(discrepancyLabel[entry.type]) })}><Symbol name="close" size={16} /></button>
      </div>)}
      {available.length > 0 && <div className="aw-actions">{available.map(type => <button key={type} type="button" className="aw-btn aw-btn--ghost aw-btn--small"
        onClick={() => setInput({ manual: [...input.manual, { type, quantity: '', description: '' }] })}><Symbol name="add" size={14} /><span>{t(discrepancyLabel[type])}</span></button>)}</div>}
    </fieldset>
  </div>
}

function ConfirmedReceipt({ item, qty }) {
  return <div className="sw-confirmed">
    <p className="sw-confirmed__badge"><Symbol name="lock" size={16} />{t('Receipt confirmed (read-only)')}</p>
    <dl className="aw-qty-grid aw-mono">
      <div><dt>{t('Received')}</dt><dd>{qty(item.receivedQuantity)}</dd></div>
      <div><dt>{t('Accepted')}</dt><dd>{qty(item.acceptedQuantity)}</dd></div>
    </dl>
    <p className="aw-small aw-muted">{item.receiverName ? t('Confirmed by {name}', { name: item.receiverName }) : t('Confirmed')} · <Instant value={item.receivedAt} /></p>
    {item.discrepancies.length > 0 ? <ul className="aw-badges">{item.discrepancies.map(entry => <li key={entry.type}>
      <Pill tone="error">{t(discrepancyLabel[entry.type] ?? entry.type)} · {qty(entry.affectedQuantity)} {item.unit}</Pill>
      {entry.description && <p className="aw-small"><bdi>{entry.description}</bdi></p>}</li>)}</ul>
      : <Pill tone="success">{t('No receipt discrepancy')}</Pill>}
  </div>
}
