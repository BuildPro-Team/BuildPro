import { useState } from 'react'
import { quantityError } from '../material-requests/materialRequestValidation.js'
import { ProjectNotice } from '../project-management/ProjectControls.jsx'

const pricePattern = /^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,4})?$/u
function scaledQuantity(value) {
  const [whole, decimals = ''] = value.split('.')
  return BigInt(whole + decimals.padEnd(3, '0'))
}
const daysPattern = /^(?:0|[1-9][0-9]{0,9})$/u

export function QuotationDraftForm({ workspace, initial, write, onSave, onClose, onReload }) {
  const [payment, setPayment] = useState(initial?.paymentTerms ?? '')
  const [chosen, setChosen] = useState(() => Object.fromEntries((initial?.items ?? []).map(item => [item.rfqItemId, {
    offeredQuantity: item.offeredQuantity, unitPrice: item.unitPrice, days: item.estimatedDeliveryDays?.toString() ?? '',
  }])))
  const [error, setError] = useState('')

  function choose(line, checked) {
    setChosen(previous => {
      const next = { ...previous }
      if (checked) next[line.rfqItemId] = { offeredQuantity: line.requestedQuantity, unitPrice: '', days: '' }
      else delete next[line.rfqItemId]
      return next
    })
  }

  function change(rfqItemId, key, value) {
    setChosen(previous => ({ ...previous, [rfqItemId]: { ...previous[rfqItemId], [key]: value } }))
  }

  function save(event) {
    event.preventDefault()
    if (write.pending) return
    const items = []
    for (const item of workspace.items) {
      const line = chosen[item.rfqItemId]
      if (!line) continue
      if (quantityError(line.offeredQuantity) || scaledQuantity(line.offeredQuantity) > scaledQuantity(item.requestedQuantity) ||
        !pricePattern.test(line.unitPrice) || line.days && (!daysPattern.test(line.days) || Number(line.days) > 2147483647)) {
        setError('Enter a positive quantity within the requested amount, a valid unit price, and optional whole delivery days.')
        return
      }
      items.push({ rfqItemId: item.rfqItemId, offeredQuantity: line.offeredQuantity, unitPrice: line.unitPrice,
        estimatedDeliveryDays: line.days === '' ? null : Number(line.days) })
    }
    setError('')
    onSave({ currencyCode: workspace.currencyCode, paymentTerms: payment.trim() || null, items })
  }

  return <section className="project-panel">
    <h2>{initial ? 'Edit draft quotation' : 'Create draft quotation'}</h2>
    <form className="rfq-draft" onSubmit={save} aria-busy={write.pending}>
      <label className="project-field">Payment terms (optional)<textarea disabled={write.pending} rows={3}
        maxLength={2000} value={payment} onChange={event => setPayment(event.target.value)} /></label>
      <fieldset disabled={write.pending}>
        <legend>Offered lines</legend>
        <p>Select the materials you can supply. Unit prices are in {workspace.currencyCode}.</p>
        {workspace.items.map((row, index) => {
          const label = row.materialName + ' · line ' + (index + 1)
          const line = chosen[row.rfqItemId]
          return <div key={row.rfqItemId}>
            <label className="rfq-choice">
              <input type="checkbox" checked={Boolean(line)} onChange={event => choose(row, event.target.checked)} />
              <span>{label} · {row.requestedQuantity} {row.unit} requested{row.specification && <small>{row.specification}</small>}</span>
            </label>
            {line && <div className="rfq-fields">
              <label className="project-field">{label} quantity ({row.unit})<input inputMode="decimal" required maxLength={19}
                value={line.offeredQuantity} onChange={event => change(row.rfqItemId, 'offeredQuantity', event.target.value)} /></label>
              <label className="project-field">{label} unit price ({workspace.currencyCode})<input inputMode="decimal" required maxLength={20}
                value={line.unitPrice} onChange={event => change(row.rfqItemId, 'unitPrice', event.target.value)} /></label>
              <label className="project-field">{label} delivery days (optional)<input inputMode="numeric" maxLength={10}
                value={line.days} onChange={event => change(row.rfqItemId, 'days', event.target.value)} /></label>
            </div>}
          </div>
        })}
      </fieldset>
      {error && <ProjectNotice error={{ message: error }} />}
      <ProjectNotice error={write.error} />
      {write.error && <button type="button" className="auth-secondary" onClick={onReload} disabled={write.pending}>Reload latest quotation</button>}
      <div className="project-actions">
        <button type="submit" className="auth-primary" disabled={write.pending}>{write.pending ? 'Saving…' : 'Save draft quotation'}</button>
        <button type="button" className="auth-secondary" disabled={write.pending} onClick={onClose}>Close form</button>
      </div>
    </form>
  </section>
}
