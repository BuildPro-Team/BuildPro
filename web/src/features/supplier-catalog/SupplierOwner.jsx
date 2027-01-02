import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useId, useState } from 'react'
import { refreshAfterWrite } from './supplierApi.js'
import { availabilityLabel, availabilityLabels, listingChanges, SupplierValidationError, hasFieldError } from './supplierValidation.js'
import { useSupplierRead, useSupplierWrite } from './useSupplierRequests.js'
import { ReferenceField, SupplierError, SupplierFieldError, SupplierFilters, SupplierPagination,
  SupplierReadState } from './SupplierControls.jsx'
import { t } from '../../i18n/i18n.js'
import { EmptyState } from '../../components/EmptyState.jsx'

async function ownProfileOrAbsent(api, signal) {
  try { return await api.ownProfile(signal) } catch (error) {
    if (error.status === 404) return null
    throw error
  }
}

export function SupplierOwner({ api, catalog, onSessionExpired }) {
  const load = useCallback(signal => ownProfileOrAbsent(api, signal), [api])
  const request = useSupplierRead(load)
  return <section className="projects-page supplier-page">
    <header className="project-page-header"><div><h1>{t("Supplier Catalog")}</h1><p>{t("Manage your organization’s supplier profile and material listings.")}</p></div></header>
    <SupplierReadState request={request} loading={t("Loading supplier profile…")} />
    {request.status === 'ready' && <ProfileEditor api={api} catalog={catalog} initial={request.data} onSessionExpired={onSessionExpired} />}
  </section>
}

function ProfileEditor({ api, catalog, initial, onSessionExpired }) {
  const [profile, setProfile] = useState(initial)
  const [draft, setDraft] = useState(null)
  const [needsRefresh, setNeedsRefresh] = useState(false)
  const [notice, setNotice] = useState('')
  const [displayError, setDisplayError] = useState(true)
  const nameId = useId()
  const write = useSupplierWrite()
  const active = profile?.resource.status === 'ACTIVE'
  const error = displayError ? write.error : null
  const invalid = hasFieldError(error, 'companyName')

  async function recover(error, signal) {
    if (!refreshAfterWrite(error)) return
    setNeedsRefresh(true)
    try {
      const latest = await ownProfileOrAbsent(api, signal)
      if (!signal.aborted) { setProfile(latest); setNeedsRefresh(false) }
    } catch { /* Keep the draft and require a successful refresh before writing again. */ }
  }

  function submit(action, message) {
    setNotice('')
    setDisplayError(true)
    void write.run(action, { failure: recover, success: value => { setProfile(value); setNotice(message); setDraft(null) } })
  }

  function refresh() {
    setDisplayError(true)
    void write.run(signal => ownProfileOrAbsent(api, signal), {
      success: value => { setProfile(value); setNeedsRefresh(false); setNotice('Profile refreshed.') },
    })
  }

  return <>
    <article className="project-panel supplier-panel">
      <div className="project-section-header">
        <div><h2>{profile ? t('Your supplier profile') : t('Create your supplier profile')}</h2>
          {profile && <p className={`project-status project-status--${active ? 'active' : 'completed'}`}>{active ? t('Active') : t('Inactive')}</p>}
        </div>
        {profile && <button type="button" className="auth-secondary" disabled={write.pending || needsRefresh}
          onClick={() => {
            setNotice(''); setDisplayError(true)
            void write.run(signal => api.setActive(!active, profile.revision, signal), {
              failure: recover, success: value => { setProfile(value); setNotice(active ? 'Profile deactivated.' : 'Profile activated.') },
            })
          }}>{active ? t('Deactivate profile') : t('Activate profile')}</button>}
      </div>
      {profile && !active && <p className="project-readonly">{t("Your listings are retained and hidden from buyers. Activate your profile to add or edit listings.")}</p>}
      <form className="project-name-form" noValidate onSubmit={event => {
        event.preventDefault()
        if (write.pending || needsRefresh) return
        const name = draft ?? profile?.resource.companyName ?? ''
        submit(signal => profile ? api.renameProfile(name, profile.revision, signal) : api.createProfile(name, signal),
          profile ? 'Display name saved.' : 'Supplier profile created.')
      }}>
        <label className="project-field">{t("Supplier display name")}<input required disabled={write.pending} value={draft ?? profile?.resource.companyName ?? ''} aria-invalid={invalid}
            aria-describedby={invalid ? nameId : undefined} onChange={event => { setDraft(event.target.value); setDisplayError(false) }} />
          <SupplierFieldError error={error} field="companyName" id={nameId} />
        </label>
        <div className="supplier-actions">
          <button type="submit" className="auth-primary supplier-button" disabled={write.pending || needsRefresh}>
            {profile ? t('Save display name') : t('Create profile')}</button>
          {needsRefresh && <button type="button" className="auth-secondary" disabled={write.pending} onClick={refresh}>{t("Refresh profile")}</button>}
        </div>
      </form>
      <SupplierError error={error} />
      {notice && <p role="status">{t(notice)}</p>}
    </article>
    {profile && <OwnerListings api={api} catalog={catalog} active={active && !needsRefresh}
      onSessionExpired={onSessionExpired} onInactive={() => { setNeedsRefresh(true); refresh() }} />}
  </>
}

function OwnerListings({ api, catalog, active, onSessionExpired, onInactive }) {
  const [query, setQuery] = useState({})
  const [editor, setEditor] = useState(null)
  const [notice, setNotice] = useState('')
  const load = useCallback(async signal => {
    const page = await api.ownListings(query, signal)
    const data = await Promise.all(page.data.map(async item => {
      let name = 'Material name unavailable'
      try { name = (await catalog.getMaterial(item.materialId, signal)).resource.name } catch (error) {
        if (signal.aborted) throw error
        if (error.status === 401) { onSessionExpired(); throw error }
      }
      return { ...item, name }
    }))
    return { ...page, data }
  }, [api, catalog, query, onSessionExpired])
  const request = useSupplierRead(load)
  return <article className="project-panel supplier-panel">
    <div className="project-section-header"><h2>{t("Your material listings")}</h2>
      {active && !editor && <button type="button" className="auth-secondary" onClick={() => { setNotice(''); setEditor({}) }}>{t("Add listing")}</button>}
    </div>
    {editor && <ListingEditor key={editor.id ?? 'new'} api={api} catalog={catalog} selection={editor} active={active}
      onInactive={onInactive} onClose={() => setEditor(null)} onSaved={() => {
        setEditor(null); setNotice('Listing saved.'); request.reload()
      }} />}
    {notice && <p role="status">{t(notice)}</p>}
    <SupplierFilters catalog={catalog} label={t("Search materials or supplier SKUs")} onApply={setQuery} />
    <SupplierReadState request={request} loading={t("Loading your material listings…")} />
    {request.data && <>
      {request.data.data.length ? <ul className="supplier-results">
        {request.data.data.map(item => <li key={item.supplierMaterialId}>
          <div><RecordImage kind="supplier-products" id={item.supplierMaterialId} className="bp-record-mark" alt={t('Product image')} />
          <h3>{item.name}</h3><p>{t(availabilityLabel(item.availabilityStatus))}</p>
            {item.supplierProductCode && <p>{t("SKU")}{' '}{item.supplierProductCode}</p>}
            {item.productDescription && <p className="supplier-description">{item.productDescription}</p>}
          </div>
          {active && !editor && <button type="button" className="auth-secondary" aria-label={t('Edit listing: {name}', { name: item.name })}
            onClick={() => { setNotice(''); setEditor({ id: item.supplierMaterialId, name: item.name }) }}>{t("Edit listing")}</button>}
        </li>)}
      </ul> : <EmptyState role="status" variant="search" title={t("No supplier listings match these filters.")} />}
      <SupplierPagination page={request.data.page} onPage={page => setQuery({ ...query, page })} />
    </>}
  </article>
}

function ListingEditor({ api, catalog, selection, active, onClose, onSaved, onInactive }) {
  const load = useCallback(signal => selection.id ? api.ownListing(selection.id, signal) : Promise.resolve(null), [api, selection.id])
  const request = useSupplierRead(load)
  return <section className="supplier-editor" aria-label={selection.id ? t('Edit listing') : t('Add listing')}>
    <h3>{selection.id ? t('Edit {name}', { name: selection.name }) : t('Add listing')}</h3>
    <SupplierReadState request={request} loading={t("Loading listing details…")} />
    {request.status === 'ready' ? <ListingForm api={api} catalog={catalog} initial={request.data} active={active}
      onClose={onClose} onSaved={onSaved} onInactive={onInactive} />
      : <button type="button" className="auth-secondary" onClick={onClose}>{t("Cancel listing")}</button>}
  </section>
}

function ListingForm({ api, catalog, initial, active, onClose, onSaved, onInactive }) {
  const [listing, setListing] = useState(initial)
  const [draft, setDraft] = useState({})
  const [material, setMaterial] = useState(null)
  const [displayError, setDisplayError] = useState(true)
  const [needsRefresh, setNeedsRefresh] = useState(false)
  const [alreadyExists, setAlreadyExists] = useState(false)
  const [refreshed, setRefreshed] = useState(false)
  const uid = useId()
  const write = useSupplierWrite()
  const error = displayError ? write.error : null
  const getField = key => Object.hasOwn(draft, key) ? draft[key] : listing?.resource[key]
  function field(name) {
    const invalid = hasFieldError(error, name)
    return {
      value: getField(name) ?? '',
      disabled: write.pending,
      'aria-invalid': invalid,
      'aria-describedby': invalid ? uid + name : undefined,
      onChange: event => {
        const value = event.target.value
        setDisplayError(false)
        setDraft(previous => ({ ...previous, [name]: name === 'availabilityStatus' && !value ? null : value }))
      },
    }
  }
  function fieldError(name) {
    return <SupplierFieldError error={error} field={name} id={uid + name} />
  }
  async function readCurrent(signal) {
    if (listing) return { latest: await api.ownListing(listing.resource.supplierMaterialId, signal) }
    if (material) {
      const entries = await api.ownListings({ materialId: material.id, page: 1 }, signal)
      return { exists: entries.data.length > 0 }
    }
    return {}
  }
  function updateCurrent({ latest, exists }) {
    if (latest) setListing(latest)
    if (exists) setAlreadyExists(true)
    setRefreshed(true)
    setNeedsRefresh(false)
  }
  async function recover(error, signal) {
    if (error.code === 'SUPPLIER_INACTIVE') onInactive()
    if (!refreshAfterWrite(error)) return
    setNeedsRefresh(true)
    try {
      const updated = await readCurrent(signal)
      if (!signal.aborted) updateCurrent(updated)
    } catch { /* Keep the draft and require a successful refresh before saving again. */ }
  }

  return <form className="project-name-form supplier-listing-form" noValidate onSubmit={event => {
    event.preventDefault()
    if (write.pending || needsRefresh || alreadyExists || !active) return
    setDisplayError(true)
    void write.run(signal => {
      if (!listing) return api.createListing(material?.id, draft, signal)
      const changes = listingChanges(draft, listing.resource)
      if (!Object.keys(changes).length) throw new SupplierValidationError('listing', 'There are no changes to save.')
      return api.editListing(listing.resource.supplierMaterialId, changes, listing.revision, signal)
    }, { success: onSaved, failure: recover })
  }}>
    {listing && <RecordImage kind="supplier-products" id={listing.resource.supplierMaterialId} className="bp-record-photo" alt={t('Product image')} edit={active && !write.pending}
      onChanged={() => write.run(signal => api.ownListing(listing.resource.supplierMaterialId, signal), {
        success: latest => {
          if (!Object.keys(listingChanges(latest.resource, listing.resource)).length) setListing(latest)
        },
      })} />}
    {!listing && <div>
      <ReferenceField catalog={catalog} value={material} required disabled={write.pending}
        errorId={hasFieldError(error, 'materialId') ? uid + 'materialId' : undefined} onChange={value => {
          setMaterial(value); setAlreadyExists(false); setDisplayError(false); setRefreshed(false)
        }} />
      {fieldError('materialId')}
    </div>}
    <label className="project-field">{t("Supplier SKU (optional)")}<input {...field('supplierProductCode')} />{fieldError('supplierProductCode')}
    </label>
    <label className="project-field">{t("Listing availability")}<select {...field('availabilityStatus')}>
        <option value="">{availabilityLabels.UNSPECIFIED}</option>
        <option value="AVAILABLE">{availabilityLabels.AVAILABLE}</option>
        <option value="UNAVAILABLE">{availabilityLabels.UNAVAILABLE}</option>
      </select>{fieldError('availabilityStatus')}
    </label>
    <label className="project-field">{t("Private description (optional)")}<textarea rows={4} {...field('productDescription')} />{fieldError('productDescription')}
    </label>
    <SupplierError error={error} />
    {!active && <p className="project-readonly">{t("Listing changes require an active supplier profile.")}</p>}
    {alreadyExists ? <p role="status">{t("A listing already exists for this material. Open it from your listings to make changes.")}</p>
      : refreshed && <p role="status">{t("Current listing data refreshed. Review your draft before saving again.")}</p>}
    <div className="supplier-actions">
      <button type="submit" className="auth-primary supplier-button" disabled={write.pending || needsRefresh || alreadyExists || !active}>{t("Save listing")}</button>
      <button type="button" className="auth-secondary" disabled={write.pending} onClick={onClose}>{t("Cancel listing")}</button>
      {needsRefresh && <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => {
        setDisplayError(true)
        void write.run(readCurrent, { success: updateCurrent })
      }}>{t("Refresh listing")}</button>}
    </div>
  </form>
}
