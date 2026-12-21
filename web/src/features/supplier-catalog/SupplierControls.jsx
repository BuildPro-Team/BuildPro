import { useCallback, useEffect, useId, useRef, useState } from 'react'
import { supplierMessage } from './supplierApi.js'
import { availabilityLabels, supplierQuery } from './supplierValidation.js'
import { useSupplierRead } from './useSupplierRequests.js'
import { t } from '../../i18n/i18n.js'

export function SupplierError({ error, id }) {
  return error ? <p id={id} className="project-notice project-notice--error" role="alert">{t(supplierMessage(error))}</p> : null
}

export function SupplierReadState({ request, loading }) {
  if (request.status === 'loading') return <p role="status">{t(loading)}</p>
  if (request.status === 'error') return <div className="project-state">
    <SupplierError error={request.error} />
    <button type="button" className="auth-secondary" onClick={request.reload}>{t("Retry")}</button>
  </div>
  return null
}

export function SupplierPagination({ page, onPage }) {
  if (!page.totalPages) return null
  return <nav className="project-pagination" aria-label={t("Pagination")}>
    <button type="button" className="auth-secondary" disabled={page.number <= 1} onClick={() => onPage(page.number - 1)}>{t("Previous")}</button>
    <span role="status">{t('Page {page} of {total}', { page: page.number, total: page.totalPages })}</span>
    <button type="button" className="auth-secondary" disabled={page.number >= Math.min(page.totalPages, 10_000)}
      onClick={() => onPage(page.number + 1)}>{t("Next")}</button>
  </nav>
}

export function SupplierFilters({ catalog, label, onApply }) {
  const [search, setSearch] = useState('')
  const [availability, setAvailability] = useState('')
  const [material, setMaterial] = useState(null)
  const [category, setCategory] = useState(null)
  const [error, setError] = useState(null)
  const errorId = useId()
  const availabilityId = useId()
  function apply(event) {
    event.preventDefault()
    const query = { search, availabilityStatus: availability, materialId: material?.id, materialCategoryId: category?.id, page: 1 }
    try { supplierQuery(query) } catch (failure) { setError(failure); return }
    setError(null)
    onApply(query)
  }

  return <form className="supplier-filters" aria-label={t("Catalog filters")} onSubmit={apply}>
    <label className="project-field">{t(label)}
      <input type="search" value={search} onChange={event => { setSearch(event.target.value); setError(null) }}
        aria-invalid={Boolean(error?.fieldErrors?.search)} aria-describedby={error ? errorId : undefined} />
    </label>
    <div className="project-field"><label htmlFor={availabilityId}>{t("Availability")}</label>
      <select id={availabilityId} value={availability} onChange={event => setAvailability(event.target.value)}>
        <option value="">{t("Any availability")}</option>
        {Object.entries(availabilityLabels).map(([value, name]) => <option key={value} value={value}>{name}</option>)}
      </select>
    </div>
    <ReferenceField catalog={catalog} value={material} onChange={setMaterial} />
    <ReferenceField catalog={catalog} category value={category} onChange={setCategory} />
    <button type="submit" className="auth-primary supplier-button">{t("Apply filters")}</button>
    <SupplierError error={error} id={errorId} />
  </form>
}

export function ReferenceField({ catalog, category = false, required = false, value, onChange, errorId, disabled = false }) {
  const [open, setOpen] = useState(false)
  const label = category ? 'Category' : 'Material'
  const trigger = useRef(null)
  function close() { setOpen(false); requestAnimationFrame(() => trigger.current?.focus()) }
  return <div className="project-field">
    <span>{t(label)}{required ? t(' (required)') : ''}</span>
    <div className="supplier-reference">
      <button ref={trigger} type="button" disabled={disabled} aria-haspopup="dialog" aria-describedby={errorId}
        aria-invalid={Boolean(errorId)} className="auth-secondary" onClick={() => setOpen(true)}>
        {value ? t('Change {label}: {name}', { label: t(label).toLowerCase(), name: value.name }) : t('Choose {label}', { label: t(label).toLowerCase() })}
      </button>
      {value && !required && <button type="button" className="auth-secondary" onClick={() => { onChange(null); trigger.current?.focus() }}>{t('Clear {label}', { label: t(label).toLowerCase() })}
      </button>}
    </div>
    {open && <LookupDialog catalog={catalog} category={category} onClose={close} onSelect={item => { onChange(item); close() }} />}
  </div>
}

function LookupDialog({ catalog, category, onClose, onSelect }) {
  const [input, setInput] = useState('')
  const [query, setQuery] = useState({ search: '', page: 1 })
  const modal = useRef(null)
  const titleId = useId()
  const load = useCallback(signal => (category ? catalog.listCategories : catalog.listMaterials)(
    { ...query, pageSize: 15 }, signal), [catalog, category, query])
  const result = useSupplierRead(load)
  useEffect(() => {
    const dialog = modal.current
    dialog.showModal()
    return () => dialog.close()
  }, [])
  const noun = category ? 'category' : 'material'
  return <dialog ref={modal} aria-labelledby={titleId} className="project-confirm supplier-picker"
    onCancel={event => { event.preventDefault(); onClose() }}>
    <h2 id={titleId}>{t("Choose")}{' '}{category ? t('a category') : t('a material')}</h2>
    <label className="project-field">{t("Search")}{' '}{category ? t('categories') : t('materials')}
      <input type="search" value={input} onChange={event => setInput(event.target.value)}
        onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); setQuery({ search: input, page: 1 }) } }} />
    </label>
    <div className="supplier-actions">
      <button type="button" className="auth-secondary" onClick={() => setQuery({ search: input, page: 1 })}>{t("Search")}{' '}{category ? t('categories') : t('materials')}</button>
      <button type="button" className="auth-secondary" onClick={onClose}>{t("Cancel")}</button>
    </div>
    <SupplierReadState request={result} loading={t('Loading {noun} options…', { noun: t(noun) })} />
    {result.status === 'ready' && (result.data.data.length === 0 ? <p role="status">{t("No matches.")}</p> : <ul className="supplier-options">
      {result.data.data.map(item => {
        const id = category ? item.materialCategoryId : item.materialId
        return <li key={id}><button type="button" className="auth-secondary" onClick={() => onSelect({ id, name: item.name })}>
          {item.name}
        </button></li>
      })}
    </ul>)}
    {result.data && <SupplierPagination page={result.data.page} onPage={page => setQuery({ ...query, page })} />}
  </dialog>
}

export function SupplierFieldError({ error, field, id }) {
  const message = error?.fieldErrors?.[field] ?? (error?.fields?.includes(field) ? 'The supplied value is invalid.' : '')
  return message ? <span id={id} className="project-field-error">{t(message)}</span> : null
}
