import { useCallback, useMemo, useState } from 'react'
import { followLink, navigate, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { canViewSupplierRfqs } from '../rfq-management/rfqApi.js'
import { selectionQuantity } from '../purchase-orders/purchaseOrderApi.js'
import { canViewBuyerDeliveries, createDeliveryApi } from './deliveryApi.js'
import '../rfq-management/rfq.css'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { DeliveryTimeline } from './DeliveryTimeline.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'
import { StatusBadge } from '../../components/StatusBadge.jsx'

const statuses = { PREPARING: 'Preparing', DISPATCHED: 'Dispatched', DELIVERED: 'Delivered' }
const discrepancyLabels = { SHORTAGE: 'Shortage', EXCESS: 'Excess', DAMAGED: 'Damaged', INCORRECT: 'Incorrect material', QUALITY: 'Quality issue', REJECTED: 'Rejected' }
const manualTypes = ['DAMAGED', 'INCORRECT', 'QUALITY', 'REJECTED']
const dateTime = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
const time = value => <time dateTime={value}>{dateTime.format(new Date(value))}</time>
const shipmentPath = supplier => (supplier ? '/supplier' : '') + '/deliveries'
const orderPath = (supplier, id) => (supplier ? '/supplier' : '') + '/purchase-orders/' + id + '/deliveries'
const link = (href, label) => <a className="project-text-link" href={href} onClick={followLink}>{label}</a>

export function DeliveryRoute({ auth, supplier, deliveryId, orderId }) {
  const api = useMemo(() => createDeliveryApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  if (!(supplier ? canViewSupplierRfqs(user) : canViewBuyerDeliveries(user))) {
    return <section className="projects-page"><h1>{t("Delivery access unavailable")}</h1>{link('/', t('Back to account'))}</section>
  }

  return <DeliveryPage key={`${supplier}:${deliveryId ?? orderId ?? ''}`} api={api} supplier={supplier}
    deliveryId={deliveryId} orderId={orderId} onError={onError} />
}

function DeliveryPage({ api, supplier, deliveryId, orderId, onError }) {
  const [page, setPage] = useState(1)
  const load = useCallback(signal => deliveryId ? api.detail(supplier, deliveryId, signal)
    : orderId ? api.workspace(supplier, orderId, signal) : api.list(supplier, page, signal), [api, supplier, deliveryId, orderId, page])
  const read = useProjectRead(load, null, onError)
  const title = deliveryId ? 'Shipment details' : orderId ? 'Order fulfillment' : 'Deliveries'
  return <section className="projects-page">
    {(orderId || deliveryId) && link(shipmentPath(supplier), t('← All deliveries'))}
    <header className="project-page-header"><h1>{t(title)}</h1></header>
    {read.status === 'loading' && <ProjectLoading label={t("delivery information")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.data && (deliveryId
      ? <ShipmentDetail api={api} supplier={supplier} read={read} />
      : orderId ? <Workspace api={api} supplier={supplier} read={read} />
      : <><ShipmentList rows={read.data.data} supplier={supplier} />
        <ProjectPagination page={read.data.page} onPage={setPage} label={t("Deliveries")} /></>)}
  </section>
}

function ShipmentList({ rows, supplier }) {
  if (!rows.length) return <EmptyState role="status" variant="delivery" title={t("No shipments yet.")} />
  return <ul className="rfq-list">{rows.map(row => <li key={row.deliveryId} className="project-panel bp-record">
    <span className="bp-record__icon" aria-hidden="true"><Icon name="delivery" size={20} /></span>
    {link(shipmentPath(supplier) + '/' + row.deliveryId, t('Shipment {id} · {title}', { id: row.deliveryId.slice(-8), title: row.order.rfqTitle }))}
    <p>{row.order.poNumber} · {row.order.supplierName}</p>
    <p className="bp-status-line"><StatusBadge status={row.status}>{t(statuses[row.status])}</StatusBadge><span>{t('{received} of {total} lines received', { received: row.confirmedCount, total: row.itemCount })}{row.expectedDeliveryDate && <>{' '}{t("· Expected")}{' '}<time dateTime={row.expectedDeliveryDate}>{row.expectedDeliveryDate}</time></>}</span></p>
  </li>)}</ul>
}

function Fulfillment({ lines }) {
  return <section className="project-panel">
    <h2>{t("Order quantities")}</h2>
    <ul className="rfq-list">{lines.map(line => <li key={line.purchaseOrderItemId}>
      <strong>{line.materialName} · {line.unit}</strong>
      {line.specification && <p>{line.specification}</p>}
      <p>{t("Ordered")}{' '}{line.orderedQuantity}{' '}{t("· Shipped")}{' '}{line.shippedQuantity}{' '}{t("· Received")}{' '}{line.receivedQuantity}</p>
      <p>{t("Accepted")}{' '}{line.acceptedQuantity}{' '}{t("· Remaining")}{' '}{line.remainingQuantity}{' '}{t("· Available to ship")}{' '}{line.availableToShip}</p>
    </li>)}</ul>
  </section>
}

function Workspace({ api, supplier, read }) {
  const { data: view, etag } = read.data
  const { order, lines, shipments, canCreate } = view
  const write = useProjectWrite()
  const [editing, setEditing] = useState(false)
  async function create(body) {
    const result = await write.run(signal => api.create(order.purchaseOrderId, etag, body, signal))
    if (result.error && [401, 403, 404].includes(result.error.status)) read.fail(result.error)
    if (result.ok) navigate(shipmentPath(true) + '/' + result.value.data.shipment.deliveryId)
  }
  return <>
    <p>{order.rfqTitle} · {order.poNumber} · {order.supplierName}</p>
    <Fulfillment lines={lines} />
    <ProjectNotice error={write.error} />
    {write.error && <button type="button" className="auth-secondary" onClick={read.reload}>{t("Reload order")}</button>}
    {canCreate && !editing && <p><button type="button" className="auth-primary"
      disabled={!lines.some(line => selectionQuantity(line.availableToShip) > 0n)}
      onClick={() => setEditing(true)}>{t("Create shipment")}</button></p>}
    {editing && <ShipmentForm lines={lines} pending={write.pending} onCreate={create}
      onClose={() => { write.clear(); setEditing(false) }} />}
    <h2>{t("Shipments")}</h2>
    <ShipmentList rows={shipments} supplier={supplier} />
  </>
}

function ShipmentForm({ lines, pending, onCreate, onClose }) {
  const [date, setDate] = useState('')
  const [values, setValues] = useState({})
  const [error, setError] = useState('')
  function submit(event) {
    event.preventDefault()
    const items = []
    for (const line of lines) {
      const shippedQuantity = values[line.purchaseOrderItemId]?.trim()
      if (!shippedQuantity) continue
      const amount = selectionQuantity(shippedQuantity)
      if (amount == null || amount <= 0n || amount > selectionQuantity(line.availableToShip)) {
        setError('Enter positive shipment quantities within the available amounts, with up to three decimals.')
        return
      }
      items.push({ purchaseOrderItemId: line.purchaseOrderItemId, shippedQuantity })
    }
    if (!items.length) { setError('Enter a quantity for at least one line.'); return }
    setError('')
    onCreate({ expectedDeliveryDate: date || null, items })
  }
  return <form className="project-panel rfq-draft" onSubmit={submit}>
    <h2>{t("New shipment")}</h2>
    <p>{t("Leave a quantity blank to skip that order line.")}</p>
    <label className="project-field">{t("Expected arrival (optional)")}<input type="date" value={date} disabled={pending} onChange={event => setDate(event.target.value)} />
    </label>
    {lines.map(line => <label className="project-field" key={line.purchaseOrderItemId}>{t("Shipment quantity for")}{' '}{line.materialName}{line.specification && ` · ${line.specification}`}
      <small>{line.availableToShip} {line.unit}{' '}{t("available")}</small>
      <input inputMode="decimal" maxLength={19} disabled={pending || !(selectionQuantity(line.availableToShip) > 0n)}
        value={values[line.purchaseOrderItemId] ?? ''}
        onChange={event => setValues({ ...values, [line.purchaseOrderItemId]: event.target.value })} />
    </label>)}
    {error && <ProjectNotice error={new Error(error)} />}
    <div className="project-actions"><button className="auth-primary" disabled={pending}>{t("Save shipment")}</button>
      <button type="button" className="auth-secondary" disabled={pending} onClick={onClose}>{t("Close shipment form")}</button></div>
  </form>
}

function ShipmentDetail({ api, supplier, read }) {
  const { data: view, etag } = read.data
  const { shipment, items, fulfillment, canReceive } = view
  const write = useProjectWrite()
  const [selectedId, setSelectedId] = useState(null)
  const [confirmation, setConfirmation] = useState(null)

  async function change(operation) {
    const result = await write.run(operation)
    setConfirmation(null)
    if (result.error && [401, 403, 404].includes(result.error.status)) read.fail(result.error)
    if (result.ok) { setSelectedId(null); read.replace(result.value) }
  }

  function logistics(action, body) {
    return change(signal => api.logistics(shipment.deliveryId, action, etag, body, signal))
  }

  return <>
    {!supplier && <p>{link(newConversationPath('DELIVERY', shipment.deliveryId), t('Start conversation'))}</p>}
    <p>{shipment.order.rfqTitle} · {shipment.order.supplierName}</p>
    <p>{link(orderPath(supplier, shipment.order.purchaseOrderId), t('{poNumber} fulfillment', { poNumber: shipment.order.poNumber }))}</p>
    <p className="bp-status-line"><StatusBadge status={shipment.status}>{t(statuses[shipment.status])}</StatusBadge><span>{t('{received} of {total} lines received', { received: shipment.confirmedCount, total: shipment.itemCount })}</span></p>
    {shipment.expectedDeliveryDate && <p>{t("Expected")}{' '}{shipment.expectedDeliveryDate}</p>}
    <DeliveryTimeline shipment={shipment} formatTime={time} />
    <ProjectNotice error={write.error} />
    <button type="button" className="auth-secondary" disabled={write.pending}
      onClick={() => { setSelectedId(null); write.clear(); read.reload() }}>{t("Reload shipment")}</button>
    {view.canSetExpectedDate && <ExpectedDate key={shipment.expectedDeliveryDate ?? 'none'}
      value={shipment.expectedDeliveryDate} pending={write.pending} onSave={date => logistics('expected-date', { expectedDeliveryDate: date })} />}
    <div className="project-actions">
      {view.canDispatch && <button type="button" className="auth-primary" disabled={write.pending}
        onClick={() => setConfirmation({ title: 'Dispatch this shipment?', label: 'Confirm dispatch', run: () => logistics('dispatch') })}>{t("Dispatch shipment")}</button>}
      {view.canMarkDelivered && <button type="button" className="auth-primary" disabled={write.pending}
        onClick={() => setConfirmation({ title: 'Mark shipment delivered?', label: 'Confirm arrival', run: () => logistics('deliver') })}>{t("Mark delivered")}</button>}
    </div>
    <h2>{t("Shipment lines")}</h2>
    <ul className="rfq-list">{items.map(item => <li className="project-panel" key={item.deliveryItemId}>
      <h3>{item.materialName}</h3>
      {item.specification && <p>{item.specification}</p>}
      <p>{shipment.status === 'PREPARING' ? t('Shipment quantity') : t('Shipped')} · {item.shippedQuantity} {item.unit}</p>
      {item.receivedAt ? <>
        <p>{t("Received")}{' '}{item.receivedQuantity}{' '}{t("· Accepted")}{' '}{item.acceptedQuantity} {item.unit}</p>
        <p>{item.receiverName ? t('Confirmed {date} by {name}', { date: dateTime.format(new Date(item.receivedAt)), name: item.receiverName }) : t('Confirmed {date}', { date: dateTime.format(new Date(item.receivedAt)) })}</p>
        {item.discrepancies.length > 0 && <ul>{item.discrepancies.map(problem =>
          <li key={problem.type}>{t(discrepancyLabels[problem.type])} · {problem.affectedQuantity} {item.unit}
            {problem.description && <p>{t(problem.description)}</p>}</li>)}</ul>}
      </> : <p>{t("Awaiting receipt")}</p>}
      {canReceive && !item.receivedAt && selectedId !== item.deliveryItemId &&
        <button type="button" className="auth-secondary" disabled={write.pending}
          onClick={() => { write.clear(); setSelectedId(item.deliveryItemId) }}>{t("Receive")}{' '}{item.materialName}</button>}
      {canReceive && !item.receivedAt && selectedId === item.deliveryItemId &&
        <ReceiptForm item={item} remaining={fulfillment.find(row => row.purchaseOrderItemId === item.purchaseOrderItemId)?.remainingQuantity}
          pending={write.pending} onClose={() => { write.clear(); setSelectedId(null) }} onReview={body => setConfirmation({
            title: 'Confirm this receipt?', label: 'Confirm receipt',
            run: () => change(signal => api.receive(shipment.deliveryId, item.deliveryItemId, etag, body, signal)),
          })} />}
    </li>)}</ul>
    <Fulfillment lines={fulfillment} />
    {confirmation && <ProjectConfirm title={t(confirmation.title)} confirmLabel={t(confirmation.label)}
      onCancel={() => setConfirmation(null)} onConfirm={confirmation.run} pending={write.pending}>
      <p>{confirmation.label === 'Confirm receipt' ? t('The confirmed quantities and discrepancies become read-only.') : t('This updates the shipment status for the buyer.')}</p>
    </ProjectConfirm>}
  </>
}

function ExpectedDate({ value, pending, onSave }) {
  const [date, setDate] = useState(value ?? '')
  return <form className="rfq-fields" onSubmit={event => { event.preventDefault(); onSave(date || null) }}>
    <label className="project-field">{t("Expected arrival (optional)")}<input type="date" value={date} onChange={event => setDate(event.target.value)} disabled={pending} />
    </label>
    <button className="auth-secondary" disabled={pending || date === (value ?? '')}>{t("Save expected arrival")}</button>
  </form>
}

function ReceiptForm({ item, remaining, pending, onReview, onClose }) {
  const [received, setReceived] = useState('')
  const [accepted, setAccepted] = useState('')
  const [differences, setDifferences] = useState({})
  const [error, setError] = useState('')
  function edit(type, field, value) { setDifferences({ ...differences, [type]: { ...differences[type], [field]: value } }) }
  function review(event) {
    event.preventDefault()
    const actual = selectionQuantity(received.trim())
    const kept = selectionQuantity(accepted.trim())
    const shipped = selectionQuantity(item.shippedQuantity)
    const open = selectionQuantity(remaining)
    if (actual == null || kept == null || shipped == null || open == null || kept > actual || kept > shipped || kept > open) {
      setError('Enter actual and accepted quantities with up to three decimals. Acceptance must fit the receipt, shipment and remaining order.')
      return
    }
    let explained = 0n
    const discrepancies = []
    for (const type of manualTypes) {
      const affectedQuantity = differences[type]?.quantity?.trim()
      if (!affectedQuantity) continue
      const value = selectionQuantity(affectedQuantity)
      if (value == null || value <= 0n) { setError('Each reported discrepancy needs a positive quantity.'); return }
      explained += value
      discrepancies.push({ type, affectedQuantity, description: differences[type]?.description?.trim() || null })
    }
    if (explained !== (actual < shipped ? actual : shipped) - kept) {
      setError('Account for the unaccepted portion with the discrepancy quantities below. Shortage and excess are recorded automatically.')
      return
    }
    setError('')
    onReview({ receivedQuantity: received.trim(), acceptedQuantity: accepted.trim(), discrepancies })
  }
  return <form className="rfq-draft" onSubmit={review}>
    <h4>{t("Receive")}{' '}{item.materialName}</h4>
    <p>{t("Enter the full physical quantity. Shortages and excess are recorded automatically.")}</p>
    <div className="rfq-fields">
      <label className="project-field">{t("Actual received quantity")}<input inputMode="decimal" maxLength={19} value={received} disabled={pending} onChange={event => setReceived(event.target.value)} />
      </label>
      <label className="project-field">{t("Accepted quantity")}<input inputMode="decimal" maxLength={19} value={accepted} disabled={pending} onChange={event => setAccepted(event.target.value)} />
      </label>
    </div>
    <fieldset><legend>{t("Discrepancies in the unaccepted portion")}</legend>
      {manualTypes.map(type => <div className="rfq-fields" key={type}>
        <label className="project-field">{t(discrepancyLabels[type])}{' '}{t("quantity")}<input inputMode="decimal" maxLength={19} value={differences[type]?.quantity ?? ''} disabled={pending}
            onChange={event => edit(type, 'quantity', event.target.value)} />
        </label>
        {differences[type]?.quantity && <label className="project-field">{t(discrepancyLabels[type])}{' '}{t("description (optional)")}<input maxLength={2000} value={differences[type]?.description ?? ''} disabled={pending}
            onChange={event => edit(type, 'description', event.target.value)} />
        </label>}
      </div>)}
    </fieldset>
    {error && <ProjectNotice error={new Error(error)} />}
    <div className="project-actions"><button className="auth-primary" disabled={pending}>{t("Review receipt")}</button>
      <button type="button" className="auth-secondary" onClick={onClose} disabled={pending}>{t("Close receipt form")}</button></div>
  </form>
}
