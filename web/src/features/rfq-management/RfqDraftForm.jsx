import { useCallback, useId, useState } from 'react'
import { quantityError } from '../material-requests/materialRequestValidation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { t } from '../../i18n/i18n.js'

function localValue(timestamp) {
  if (!timestamp) return ''
  const time = new Date(timestamp)
  return new Date(time.getTime() - time.getTimezoneOffset() * 60000).toISOString().slice(0, 19)
}

function selections(rfq) {
  const lines = new Map(rfq?.items.map(item => [item.rfqItemId, item]))
  return Object.fromEntries((rfq?.sources ?? []).map(source => [source.materialRequestItemId, {
    ...source,
    label: lines.get(source.rfqItemId)?.materialName,
    quantity: source.allocatedQuantity,
    unit: lines.get(source.rfqItemId)?.unit,
  }]))
}

export function RfqDraftForm({ api, supplierApi, projectId, initial, onSave, onClose, onReload, onError, write }) {
  const fieldId = useId()
  const [title, setTitle] = useState(initial?.title ?? '')
  const [currency, setCurrency] = useState(initial?.currencyCode ?? '')
  const [deadline, setDeadline] = useState(localValue(initial?.submissionDeadline))
  const [selected, setSelected] = useState(() => selections(initial))
  const [invites, setInvites] = useState(() => Object.fromEntries((initial?.suppliers ?? []).map(row => [row.supplierId, row])))
  const [error, setError] = useState('')
  const [demandPage, setDemandPage] = useState(1)
  const [supplierPage, setSupplierPage] = useState(1)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const loadDemand = useCallback(signal => api.demand(projectId, demandPage, signal), [api, projectId, demandPage])
  const loadSuppliers = useCallback(signal => supplierApi.directory({ search, page: supplierPage, pageSize: 25 }, signal),
    [supplierApi, search, supplierPage])
  const demand = useProjectRead(loadDemand, null, onError)
  const suppliers = useProjectRead(loadSuppliers, null, onError)

  function submit(event) {
    event.preventDefault()
    if (write.pending) return
    const date = new Date(deadline)
    if (!title.trim()) return setError('Enter a title.')
    if (!/^[A-Z]{3}$/u.test(currency)) return setError('Enter a three-letter ISO 4217 currency code.')
    if (!Number.isFinite(+date) || +date <= Date.now()) return setError('Choose a future response deadline.')
    const sources = Object.values(selected).map(row => ({ materialRequestItemId: row.materialRequestItemId, allocatedQuantity: row.quantity }))
    if (sources.length > 200 || Object.keys(invites).length > 100) return setError('Choose up to 200 source lines and 100 suppliers.')
    if (sources.some(row => quantityError(row.allocatedQuantity))) return setError('Enter a positive quantity with up to three decimal places for each selected line.')
    setError('')
    onSave({
      title: title.trim(),
      currencyCode: currency,
      submissionDeadline: deadline === localValue(initial?.submissionDeadline) ? initial.submissionDeadline : date.toISOString(),
      sources,
      supplierIds: Object.keys(invites),
    })
  }

  function chooseSource(row, checked) {
    setSelected(previous => {
      const next = { ...previous }
      if (checked) next[row.materialRequestItemId] = { ...row, label: row.materialName, quantity: Number(row.availableQuantity) > 0 ? row.availableQuantity : '' }
      else delete next[row.materialRequestItemId]
      return next
    })
  }

  function chooseSupplier(row, checked) {
    setInvites(previous => {
      const next = { ...previous }
      if (checked) next[row.supplierId] = row
      else delete next[row.supplierId]
      return next
    })
  }

  return <section className="project-panel">
    <h2>{initial ? t('Edit RFQ draft') : t('Create RFQ draft')}</h2>
    <form className="rfq-draft" onSubmit={submit} aria-busy={write.pending}>
      <fieldset disabled={write.pending}>
        <legend>{t("RFQ terms")}</legend>
        <div className="rfq-fields">
          <label className="project-field">{t("Title")}<input value={title} onChange={event => setTitle(event.target.value)} maxLength={160} required /></label>
          <label className="project-field">{t("Currency (ISO 4217)")}<input value={currency} onChange={event => setCurrency(event.target.value.toUpperCase())} list={fieldId} maxLength={3} required /></label>
          <datalist id={fieldId}><option value="ILS" /><option value="JOD" /><option value="USD" /><option value="EUR" /></datalist>
          <label className="project-field">{t("Response deadline (local time)")}<input type="datetime-local" step="1" value={deadline} onChange={event => setDeadline(event.target.value)} required /></label>
        </div>
      </fieldset>
      <fieldset disabled={write.pending}>
        <legend>{t("Approved demand")}</legend>
        {demand.status === 'loading' && <ProjectLoading label={t("approved demand")} />}
        {demand.status === 'error' && <ProjectFailure error={demand.error} onRetry={demand.reload} />}
        {demand.data && <>
          {!demand.data.data.length && <p>{t("No approved Material Request items.")}</p>}
          {demand.data.data.map(row => <label className="rfq-choice" key={row.materialRequestItemId}>
            <input type="checkbox" checked={Boolean(selected[row.materialRequestItemId])} onChange={event => chooseSource(row, event.target.checked)} />
            <span><strong>{row.materialName}</strong> · {t('{available} {unit} available of {approved}', { available: row.availableQuantity, unit: row.unit, approved: row.approvedQuantity })}<small>{t("Request")}{' '}{row.materialRequestId.slice(0, 8)}{row.specification ? ' · ' + row.specification : ''}</small></span>
          </label>)}
          <ProjectPagination page={demand.data.page} onPage={setDemandPage} label={t("Approved demand")} />
        </>}
        {Object.values(selected).map(row => <div className="rfq-quantity" key={row.materialRequestItemId}>
          <label className="project-field">{t("Quantity for")}{' '}<bdi>{row.label ?? t('Approved demand')}</bdi> · {row.materialRequestId.slice(0, 8)} ({row.unit})
            <input inputMode="decimal" maxLength={19} value={row.quantity} onChange={event => setSelected(previous => ({
              ...previous, [row.materialRequestItemId]: { ...row, quantity: event.target.value },
            }))} required />
          </label>
          <button type="button" className="auth-secondary" onClick={() => chooseSource(row, false)} aria-label={t('Remove {name} from request {request}', { name: row.label ?? t('Approved demand'), request: row.materialRequestId.slice(0, 8) })}>{t("Remove")}</button>
        </div>)}
      </fieldset>
      <fieldset disabled={write.pending}>
        <legend>{t("Invited suppliers")}</legend>
        <div className="rfq-quantity">
          <label className="project-field">{t("Search suppliers")}<input type="search" value={searchInput} onChange={event => setSearchInput(event.target.value)} maxLength={200}
            onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); setSearch(searchInput.trim()); setSupplierPage(1) } }} /></label>
          <button type="button" className="auth-secondary" onClick={() => { setSearch(searchInput.trim()); setSupplierPage(1) }}>{t("Search")}</button>
        </div>
        {suppliers.status === 'loading' && <ProjectLoading label={t("suppliers")} />}
        {suppliers.status === 'error' && <ProjectFailure error={suppliers.error} onRetry={suppliers.reload} />}
        {suppliers.data && <>
          {!suppliers.data.data.length && <p>{t("No active suppliers match.")}</p>}
          {suppliers.data.data.map(row => <label className="rfq-choice" key={row.supplierId}>
            <input type="checkbox" checked={Boolean(invites[row.supplierId])} onChange={event => chooseSupplier(row, event.target.checked)} />{row.companyName}
          </label>)}
          <ProjectPagination page={suppliers.data.page} onPage={setSupplierPage} label={t("Suppliers")} />
        </>}
        {Object.values(invites).map(row => <div className="rfq-quantity" key={row.supplierId}><span>{row.companyName}</span>
          <button type="button" className="auth-secondary" aria-label={t('Remove {name}', { name: row.companyName })} onClick={() => chooseSupplier(row, false)}>{t("Remove")}</button>
        </div>)}
      </fieldset>
      {error && <ProjectNotice error={{ message: error }} />}
      <ProjectNotice error={write.error} />
      {initial && write.error && <button type="button" className="auth-secondary" onClick={onReload} disabled={write.pending}>{t("Reload latest RFQ")}</button>}
      <div className="project-actions">
        <button type="submit" className="auth-primary" disabled={write.pending}>{write.pending ? t('Saving…') : t('Save draft')}</button>
        <button type="button" className="auth-secondary" onClick={onClose} disabled={write.pending}>{t("Close form")}</button>
      </div>
    </form>
  </section>
}
