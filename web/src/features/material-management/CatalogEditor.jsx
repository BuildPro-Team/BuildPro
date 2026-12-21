import { useEffect, useRef, useState } from 'react'
import { CatalogApiError } from './catalogApi.js'
import {
  categoryCreatePayload,
  categoryDraft,
  categoryPatchPayload,
  materialCreatePayload,
  materialDraft,
  materialPatchPayload,
} from './catalogFormModel.js'
import { CatalogValidationError } from './catalogValidation.js'
import { t } from '../../i18n/i18n.js'

function safeWriteError(error) {
  if (error instanceof CatalogApiError) {
    if (error.status === 401) return { kind: 'session', message: 'Your session has ended. Sign in again to continue.', fields: {} }
    if (error.status === 403) return { kind: 'denied', message: 'Your account is not authorized to manage the shared catalog.', fields: {} }
    if (error.status === 404) return { kind: 'missing', message: 'This catalog record no longer exists. Your unsaved input has been kept for review.', fields: {} }
    if (error.status === 409) return { kind: 'conflict', message: 'A catalog record with these values already exists, or the change conflicts with current data.', fields: error.fieldErrors }
    if (error.status === 412) return { kind: 'stale', message: 'This record changed after you opened it. Refresh the current version before deciding whether to submit again.', fields: {} }
    if (error.status === 413) return { kind: 'too-large', message: 'The catalog change is too large to send. Reduce the entered content and try again.', fields: {} }
    if (error.status === 415) return { kind: 'unsupported', message: 'The catalog change could not be sent in a supported format. Your input has been kept.', fields: {} }
    if (error.status === 422) return { kind: 'validation', message: 'Review the highlighted catalog values.', fields: error.fieldErrors }
    if (error.status === 400) return { kind: 'invalid', message: 'The catalog request could not be accepted. Review your input before trying again.', fields: error.fieldErrors }
    if (error.status === 428) return { kind: 'stale', message: 'The current record revision is required. Refresh it before submitting again.', fields: {} }
    if (error.status === 503) return { kind: 'unavailable', message: 'The catalog service is temporarily unavailable. Your input has been kept.', fields: {} }
    if (error.code === 'NETWORK_ERROR' || error.code === 'TIMEOUT') return { kind: 'uncertain', message: 'The request outcome could not be confirmed. Your input has been kept; refresh the current record before deciding whether to try again.', fields: {} }
  }
  return { kind: 'error', message: 'The catalog change could not be saved. Your input has been kept.', fields: {} }
}

export function CatalogEditor({ api, categoryOptions, editor, onCancel, onRetryCategoryOptions, onSaved, onSessionExpired }) {
  const isEdit = editor.mode === 'edit'
  const isMaterial = editor.kind === 'material'
  const [current, setCurrent] = useState(editor.resource ?? null)
  const [etag, setEtag] = useState(editor.etag ?? null)
  const [draft, setDraft] = useState(() => isMaterial ? materialDraft(editor.resource) : categoryDraft(editor.resource))
  const [pending, setPending] = useState(false)
  const [error, setError] = useState(null)
  const [refreshNotice, setRefreshNotice] = useState(null)
  const heading = useRef(null)
  const alert = useRef(null)
  const fields = useRef({})
  const active = useRef(true)
  const request = useRef(null)
  const materialOptionsReady = !isMaterial || (categoryOptions.status === 'ready' && categoryOptions.data.length > 0)
  const initialField = useRef(isMaterial && materialOptionsReady ? 'materialCategoryId' : 'name')

  useEffect(() => {
    fields.current[initialField.current]?.focus()
  }, [])
  useEffect(() => {
    if (!error) return
    const firstInvalid = ['materialCategoryId', 'name', 'defaultUnit', 'specification']
      .find(field => error.fields?.[field])
    if (firstInvalid) fields.current[firstInvalid]?.focus()
    else alert.current?.focus()
  }, [error])
  useEffect(() => {
    active.current = true
    return () => {
      active.current = false
      request.current?.abort()
    }
  }, [])

  function beginRequest() {
    request.current?.abort()
    request.current = new AbortController()
    return request.current.signal
  }

  function update(field, value) {
    setDraft(previous => ({ ...previous, [field]: value }))
    if (error?.fields?.[field]) setError(previous => ({ ...previous, fields: { ...previous.fields, [field]: undefined } }))
  }

  async function refreshVersion() {
    setPending(true)
    setError(null)
    const signal = beginRequest()
    try {
      const result = isMaterial
        ? await api.getMaterial(current.materialId, signal)
        : await api.getCategory(current.materialCategoryId, signal)
      if (!active.current) return
      setCurrent(result.resource)
      setEtag(result.etag)
      setRefreshNotice('The latest server version is loaded for comparison. Your unsaved input has been preserved.')
    } catch (caught) {
      if (!active.current) return
      const safe = safeWriteError(caught)
      setError(safe)
      if (safe.kind === 'session') onSessionExpired()
    } finally {
      if (active.current) setPending(false)
    }
  }

  async function submit(event) {
    event.preventDefault()
    if (pending) return
    setError(null)
    setRefreshNotice(null)
    let payload
    try {
      payload = isEdit
        ? isMaterial ? materialPatchPayload(draft, current) : categoryPatchPayload(draft, current)
        : isMaterial ? materialCreatePayload(draft) : categoryCreatePayload(draft)
    } catch (caught) {
      const fields = caught instanceof CatalogValidationError ? caught.errors : {}
      setError({ kind: 'validation', message: fields.request ?? 'Review the highlighted catalog values.', fields })
      return
    }
    setPending(true)
    const signal = beginRequest()
    try {
      const result = isEdit
        ? isMaterial
          ? await api.patchMaterial(current.materialId, payload, etag, current, signal)
          : await api.patchCategory(current.materialCategoryId, payload, etag, current, signal)
        : isMaterial ? await api.createMaterial(payload, signal) : await api.createCategory(payload, signal)
      if (!active.current) return
      onSaved(editor.kind, editor.mode, result)
    } catch (caught) {
      if (!active.current) return
      const safe = safeWriteError(caught)
      if (!isEdit && safe.kind === 'stale') safe.kind = 'error'
      setError(safe)
      if (safe.kind === 'session') onSessionExpired()
    } finally {
      if (active.current) setPending(false)
    }
  }

  const title = `${isEdit ? 'Edit' : 'Create'} ${isMaterial ? 'material' : 'category'}`
  return (
    <section className="catalog-editor" aria-labelledby="catalog-editor-title">
      <header>
        <div>
          <span className="eyebrow">{t("Procurement management")}</span>
          <h2 id="catalog-editor-title" tabIndex={-1} ref={heading}>{t(title)}</h2>
        </div>
        <button type="button" className="catalog-button catalog-button--quiet" disabled={pending} onClick={onCancel}>{t("Cancel")}</button>
      </header>
      {refreshNotice && <p className="catalog-notice" role="status">{t(refreshNotice)}</p>}
      {error && (
        <div className="catalog-form-error" role="alert" tabIndex={-1} ref={alert}>
          <strong>{t("Unable to save")}</strong>
          <p>{t(error.message)}</p>
          {isEdit && (error.kind === 'stale' || error.kind === 'uncertain') && <button type="button" className="catalog-button catalog-button--quiet" disabled={pending} onClick={() => void refreshVersion()}>{t("Refresh current version")}</button>}
        </div>
      )}
      {isMaterial && categoryOptions.status === 'loading' && (
        <div className="catalog-options-status" role="status">
          <strong>{t("Loading category choices")}</strong>
          <p>{t("Material changes are temporarily unavailable while categories load.")}</p>
        </div>
      )}
      {isMaterial && categoryOptions.status === 'error' && (
        <div className="catalog-options-status catalog-options-status--error" role="alert">
          <strong>{t("Category choices are unavailable")}</strong>
          <p>{t("Material changes are temporarily unavailable. Your input has been kept.")}</p>
          <button type="button" className="catalog-button catalog-button--quiet" disabled={pending} onClick={onRetryCategoryOptions}>{t("Retry category options")}</button>
        </div>
      )}
      {isMaterial && categoryOptions.status === 'ready' && categoryOptions.data.length === 0 && (
        <div className="catalog-options-status" role="status">
          <strong>{t("No material categories are available")}</strong>
          <p>{t("Create a category before creating or moving a material. Your input has been kept.")}</p>
        </div>
      )}
      <form onSubmit={submit} noValidate aria-busy={pending}>
        {isMaterial && (
          <div className="catalog-field">
            <label htmlFor="catalog-editor-category">{t("Category")}</label>
            <select id="catalog-editor-category" ref={element => { fields.current.materialCategoryId = element }} value={draft.materialCategoryId} required disabled={pending || !materialOptionsReady} aria-invalid={Boolean(error?.fields?.materialCategoryId)} aria-describedby={error?.fields?.materialCategoryId ? 'catalog-editor-category-error' : undefined} onChange={event => update('materialCategoryId', event.target.value)}>
              <option value="">{t("Select a category")}</option>
              {categoryOptions.data.map(category => <option key={category.materialCategoryId} value={category.materialCategoryId}>{category.name}</option>)}
            </select>
            {error?.fields?.materialCategoryId && <span id="catalog-editor-category-error" className="catalog-field-error">{t(error.fields.materialCategoryId)}</span>}
          </div>
        )}
        <div className="catalog-field">
          <label htmlFor="catalog-editor-name">{isMaterial ? t('Material name') : t('Category name')}</label>
          <input id="catalog-editor-name" ref={element => { fields.current.name = element }} value={draft.name} required disabled={pending} aria-invalid={Boolean(error?.fields?.name)} aria-describedby={error?.fields?.name ? 'catalog-editor-name-error' : undefined} onChange={event => update('name', event.target.value)} />
          {error?.fields?.name && <span id="catalog-editor-name-error" className="catalog-field-error">{t(error.fields.name)}</span>}
        </div>
        {isMaterial && (
          <>
            <div className="catalog-field">
              <label htmlFor="catalog-editor-default-unit">{t("Default unit")}</label>
              <input id="catalog-editor-default-unit" ref={element => { fields.current.defaultUnit = element }} value={draft.defaultUnit} required disabled={pending} aria-invalid={Boolean(error?.fields?.defaultUnit)} aria-describedby={error?.fields?.defaultUnit ? 'catalog-editor-default-unit-error' : undefined} onChange={event => update('defaultUnit', event.target.value)} />
              {error?.fields?.defaultUnit && <span id="catalog-editor-default-unit-error" className="catalog-field-error">{t(error.fields.defaultUnit)}</span>}
            </div>
            <div className="catalog-field">
              <label htmlFor="catalog-editor-specification">{t("Specification")}{' '}<span className="catalog-optional">{t("Optional")}</span></label>
              <textarea id="catalog-editor-specification" ref={element => { fields.current.specification = element }} value={draft.specification} disabled={pending} rows={5} aria-invalid={Boolean(error?.fields?.specification)} aria-describedby={error?.fields?.specification ? 'catalog-editor-specification-error' : undefined} onChange={event => update('specification', event.target.value)} />
              {error?.fields?.specification && <span id="catalog-editor-specification-error" className="catalog-field-error">{t(error.fields.specification)}</span>}
            </div>
          </>
        )}
        <button className="catalog-button" type="submit" disabled={pending || !materialOptionsReady}>{pending ? t('Saving…') : isEdit ? t('Save changes') : (isMaterial ? t('Create material') : t('Create category'))}</button>
      </form>
    </section>
  )
}
