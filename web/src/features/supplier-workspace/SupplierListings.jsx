import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useId, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { refreshAfterWrite } from '../supplier-catalog/supplierApi.js'
import { availabilityLabel, listingChanges, supplierManage } from '../supplier-catalog/supplierValidation.js'
import { TopbarActions } from '../../layouts/PageChrome.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Drawer, Empty, Failure, LinkButton, Loading, Notice, Pager, Pill, Segmented } from '../manager-workspace/ManagerKit.jsx'
import { CardMedia, PhotoHero } from '../procurement-workspace/ProcurementKit.jsx'
import { availabilityTones } from '../procurement-workspace/procurementModel.js'
import { ownProfileOrAbsent, supplierFailure, withMaterialNames } from './supplierModel.js'

const pageSize = 12
const filters = ['ALL', 'AVAILABLE', 'UNAVAILABLE', 'UNSPECIFIED']

/** SU-03 · Supplier Material Listings: catalog-backed listings with availability indications, never stock or prices. */
export function SupplierListings({ apis, onSessionExpired }) {
  const [availability, setAvailability] = useState('ALL'); const [draft, setDraft] = useState(''); const [search, setSearch] = useState('')
  const [page, setPage] = useState(1); const [view, setView] = useState('GRID'); const [editor, setEditor] = useState(null); const [notice, setNotice] = useState(''); const [revision, setRevision] = useState(0)
  const searchId = useId()
  usePageTrail([{ workspace: true }, { label: t('Supplier Profile'), href: supplierManage }, { label: t('Material Listings') }])
  const profile = useProjectRead(useCallback(signal => ownProfileOrAbsent(apis.suppliers, signal), [apis.suppliers]), null, null, revision)
  const listings = useProjectRead(useCallback(async signal => {
    const result = await apis.suppliers.ownListings({ search, availabilityStatus: availability === 'ALL' ? undefined : availability, page, pageSize }, signal)
    return { ...result, data: await withMaterialNames(apis.catalog, result.data, signal, onSessionExpired) }
  }, [apis.suppliers, apis.catalog, search, availability, page, onSessionExpired]), null, null, revision)
  const exists = profile.status === 'ready' && Boolean(profile.data)
  const active = profile.data?.resource.status === 'ACTIVE'

  return <div className="aw-page">
    <TopbarActions>
      <button type="button" className="aw-btn aw-btn--primary" disabled={!active} onClick={() => { setNotice(''); setEditor({ mode: 'create' }) }}><Symbol name="add" size={16} /><span>{t('Add listing')}</span></button>
    </TopbarActions>
    <PhotoHero image="showroom" titleId="su-listings-title" eyebrow={t('Catalog presence')} title={t('Supplier Material Listings')}
      lede={t('List shared catalog materials your organization can supply. Availability is an indication to buyers; BuildPro stores no stock quantities or public prices.')}
      caption={listings.data && <strong>{t('{count} listings', { count: formatNumber(listings.data.page.totalItems) })}</strong>} />
    {profile.status === 'error' && <Failure error={supplierFailure(profile.error)} onRetry={profile.reload} />}
    {profile.status === 'ready' && !exists && <Notice tone="warning" action={<LinkButton href={supplierManage} variant="primary">{t('Initialize profile')}</LinkButton>}>{t('Create your supplier profile before listing materials.')}</Notice>}
    {exists && !active && <Notice tone="warning" action={<LinkButton href={supplierManage}>{t('Review profile')}</LinkButton>}>{t('Your listings are retained and hidden from buyers. Activate your profile to add or edit listings.')}</Notice>}
    {notice && <Notice tone="success">{notice}</Notice>}
    <section className="aw-toolbar" aria-label={t('Listing filters')}>
      <form className="aw-search aw-search--grow" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
        <label htmlFor={searchId} className="sr-only">{t('Search materials or supplier SKUs')}</label><Symbol name="search" size={18} />
        <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search materials or supplier SKUs…')} onChange={event => setDraft(event.target.value)} />
        <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
      </form>
      <Segmented label={t('Listing view')} value={view} onChange={setView} options={[{ value: 'GRID', label: t('Gallery'), icon: 'gridView' }, { value: 'LIST', label: t('Compact List'), icon: 'viewList' }]} />
      <Chips className="aw-toolbar__chips" label={t('Filter by availability')} value={availability} onChange={value => { setAvailability(value); setPage(1) }}
        options={filters.map(value => ({ value, label: value === 'ALL' ? t('All availability') : t(availabilityLabel(value)) }))} />
    </section>
    {exists && listings.status === 'loading' && <Loading label={t('listings')} />}
    {exists && listings.status === 'error' && <Failure error={supplierFailure(listings.error)} onRetry={listings.reload} />}
    {exists && listings.data && (!listings.data.data.length ? <Empty title={t('No supplier listings match these filters.')} icon="inventory2" />
      : view === 'GRID' ? <ul className="aw-gallery aw-gallery--4" aria-label={t('Your material listings')}>{listings.data.data.map(row => <li key={row.supplierMaterialId}>
        <article className="aw-card pcw-card">
          <CardMedia><MaterialPhoto kind="supplier-products" id={row.supplierMaterialId} category={row.categoryName} name={row.name} sizes="(max-width: 760px) 100vw, 25vw" /></CardMedia>
          <div className="pcw-card__body">{row.categoryName && <span className="aw-small aw-muted">{row.categoryName}</span>}
            <h3>{row.name ? <bdi>{row.name}</bdi> : t('Material name unavailable')}</h3>
            {row.supplierProductCode && <span className="aw-mono aw-small">{t('SKU')} <bdi>{row.supplierProductCode}</bdi></span>}
            {row.productDescription && <p className="aw-small aw-muted aw-clamp"><bdi>{row.productDescription}</bdi></p>}</div>
          <div className="pcw-card__foot"><Pill tone={availabilityTones[row.availabilityStatus ?? 'UNSPECIFIED']}>{t(availabilityLabel(row.availabilityStatus))}</Pill>
            {active && <button type="button" className="aw-text-btn" onClick={() => { setNotice(''); setEditor({ mode: 'edit', id: row.supplierMaterialId, name: row.name }) }}
              aria-label={t('Edit listing: {name}', { name: row.name ?? t('Material name unavailable') })}>{t('Edit listing')}</button>}</div>
        </article></li>)}</ul>
        : <ul className="pcw-rows" aria-label={t('Your material listings')}>{listings.data.data.map(row => <li key={row.supplierMaterialId} className="pcw-row">
          <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto kind="supplier-products" id={row.supplierMaterialId} category={row.categoryName} name={row.name} sizes="56px" /></span>
            <span className="pcw-row__text"><strong>{row.name ? <bdi>{row.name}</bdi> : t('Material name unavailable')}</strong>
              <span className="aw-small aw-muted">{row.supplierProductCode ? <>{t('SKU')} <bdi>{row.supplierProductCode}</bdi></> : t('No SKU')}</span></span></span>
          <Pill tone={availabilityTones[row.availabilityStatus ?? 'UNSPECIFIED']}>{t(availabilityLabel(row.availabilityStatus))}</Pill>
          {active && <button type="button" className="aw-text-btn" onClick={() => { setNotice(''); setEditor({ mode: 'edit', id: row.supplierMaterialId, name: row.name }) }}
            aria-label={t('Edit listing: {name}', { name: row.name ?? t('Material name unavailable') })}>{t('Edit listing')}</button>}</li>)}</ul>)}
    {exists && listings.data && <Pager page={listings.data.page} onPage={setPage} label={t('Listing pages')} />}
    {editor && <ListingEditor key={editor.id ?? 'new'} apis={apis} editor={editor} onClose={() => setEditor(null)}
      onEditExisting={(id, name) => setEditor({ mode: 'edit', id, name })}
      onSaved={message => { setEditor(null); setNotice(message); setRevision(value => value + 1) }}
      onInactive={() => { setEditor(null); setRevision(value => value + 1) }} />}
  </div>
}

const availabilityChoices = [['', 'Unspecified'], ['AVAILABLE', 'Available'], ['UNAVAILABLE', 'Unavailable']]

function ListingEditor({ apis, editor, onClose, onSaved, onEditExisting, onInactive }) {
  const isEdit = editor.mode === 'edit'
  const [material, setMaterial] = useState(null); const [duplicate, setDuplicate] = useState(null)
  const [fields, setFields] = useState({ supplierProductCode: '', availabilityStatus: '', productDescription: '' })
  const [current, setCurrent] = useState(null)
  const write = useProjectWrite(); const ids = { sku: useId(), availability: useId(), description: useId(), search: useId() }
  const existing = useProjectRead(useCallback(async signal => {
    if (!isEdit) return null
    const result = await apis.suppliers.ownListing(editor.id, signal)
    setCurrent(result)
    setFields({ supplierProductCode: result.resource.supplierProductCode ?? '', availabilityStatus: result.resource.availabilityStatus ?? '', productDescription: result.resource.productDescription ?? '' })
    return result
  }, [apis.suppliers, editor.id, isEdit]))
  const values = () => ({ supplierProductCode: fields.supplierProductCode || null, availabilityStatus: fields.availabilityStatus || null, productDescription: fields.productDescription || null })

  async function pick(row) {
    setMaterial(row); setDuplicate(null); write.clear()
    const result = await write.run(signal => apis.suppliers.ownListings({ materialId: row.materialId, page: 1, pageSize: 1 }, signal))
    if (result.ok && result.value.data.length) setDuplicate(result.value.data[0])
  }

  async function refreshAfterImage() {
    const latest = await write.run(signal => apis.suppliers.ownListing(editor.id, signal))
    if (latest.ok && !Object.keys(listingChanges(latest.value.resource, current.resource)).length) setCurrent(latest.value)
  }

  async function save(event) {
    event.preventDefault()
    if (write.pending) return
    const result = await write.run(signal => {
      if (!isEdit) return apis.suppliers.createListing(material.materialId, values(), signal)
      return apis.suppliers.editListing(editor.id, listingChanges(values(), current.resource), current.revision, signal)
    })
    if (result.ok) { onSaved(isEdit ? t('Listing saved.') : t('Listing created.')); return }
    if (result.error?.code === 'SUPPLIER_INACTIVE') { onInactive(); return }
    if (isEdit && result.error && refreshAfterWrite(result.error)) {
      const latest = await write.run(signal => apis.suppliers.ownListing(editor.id, signal))
      if (latest.ok) setCurrent(latest.value)
    }
  }

  const error = write.error ? supplierFailure(write.error) : null
  const canSave = isEdit ? Boolean(current) : Boolean(material) && !duplicate
  return <Drawer kicker={t('Supplier catalog')} title={isEdit ? t('Edit listing: {name}', { name: editor.name ?? t('Material name unavailable') }) : t('Add Material Listing')} onClose={onClose} busy={write.pending} wide
    footer={<><button type="submit" form="su-listing-form" className="aw-btn aw-btn--primary" disabled={write.pending || !canSave}>{write.pending ? t('Saving…') : isEdit ? t('Save listing') : t('Create listing')}</button>
      <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={onClose}>{t('Cancel')}</button></>}>
    {!isEdit && <CatalogPicker catalog={apis.catalog} selected={material} onPick={pick} disabled={write.pending} />}
    {duplicate && <Notice tone="warning" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={() => onEditExisting(duplicate.supplierMaterialId, material.name)}>{t('Edit existing listing')}</button>}>
      {t('This material already has a listing.')}</Notice>}
    {isEdit && existing.status === 'loading' && <Loading label={t('listing')} />}
    {isEdit && existing.status === 'error' && <Failure error={supplierFailure(existing.error)} onRetry={existing.reload} />}
    {error && <Notice tone="error">{t(error.message)}</Notice>}
    {isEdit && current && <RecordImage kind="supplier-products" id={editor.id} className="bp-record-photo" alt={t('Product image')} edit={!write.pending} onChanged={refreshAfterImage} />}
    {(isEdit ? current : material && !duplicate) && <form id="su-listing-form" className="aw-form" onSubmit={save} aria-busy={write.pending}>
      <div className="aw-form__row">
        <div className="aw-field"><label htmlFor={ids.sku}>{t('Supplier SKU')} <span className="aw-muted">{t('Optional')}</span></label>
          <input id={ids.sku} value={fields.supplierProductCode} maxLength={64} disabled={write.pending} onChange={event => setFields({ ...fields, supplierProductCode: event.target.value })} /></div>
        <div className="aw-field"><label htmlFor={ids.availability}>{t('Availability')}</label>
          <select id={ids.availability} value={fields.availabilityStatus} disabled={write.pending} onChange={event => setFields({ ...fields, availabilityStatus: event.target.value })}>
            {availabilityChoices.map(([value, label]) => <option key={label} value={value}>{t(label)}</option>)}</select></div>
      </div>
      <div className="aw-field"><label htmlFor={ids.description}>{t('Product description')} <span className="aw-muted">{t('Optional')}</span></label>
        <textarea id={ids.description} rows={4} maxLength={2000} value={fields.productDescription} disabled={write.pending} onChange={event => setFields({ ...fields, productDescription: event.target.value })} /></div>
      <p className="aw-small aw-muted">{t('Availability tells buyers whether you can currently supply this material. It is not a stock level or a commercial commitment.')}</p>
    </form>}
  </Drawer>
}

function CatalogPicker({ catalog, selected, onPick, disabled }) {
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState(''); const [page, setPage] = useState(1); const id = useId()
  const materials = useProjectRead(useCallback(signal => catalog.listMaterials({ search, page, pageSize: 6, sort: 'name', direction: 'asc' }, signal), [catalog, search, page]))
  return <section aria-labelledby={`${id}-title`} className="sw-stack">
    <h3 id={`${id}-title`} className="aw-section-title">{t('Choose a catalog material')}</h3>
    <form className="aw-search aw-search--block" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
      <label htmlFor={id} className="sr-only">{t('Search materials')}</label><Symbol name="search" size={18} />
      <input id={id} type="search" value={draft} maxLength={200} placeholder={t('Search materials…')} onChange={event => setDraft(event.target.value)} />
      <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button></form>
    {materials.status === 'loading' && <Loading label={t('materials')} />}
    {materials.status === 'error' && <Failure error={materials.error} onRetry={materials.reload} />}
    {materials.data && (materials.data.data.length ? <ul className="pcw-rows">{materials.data.data.map(row => <li key={row.materialId} className={`pcw-row${selected?.materialId === row.materialId ? ' pcw-row--selected' : ''}`}>
      <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto id={row.materialId} category={row.materialCategoryName} name={row.name} sizes="56px" /></span>
        <span className="pcw-row__text"><strong><bdi>{row.name}</bdi></strong><span className="aw-small aw-muted">{row.materialCategoryName} · <span className="aw-mono">{row.defaultUnit}</span></span></span></span>
      <button type="button" className="aw-btn aw-btn--small aw-btn--secondary" disabled={disabled} aria-pressed={selected?.materialId === row.materialId} onClick={() => onPick(row)}
        aria-label={t('Choose {name}', { name: row.name })}>{selected?.materialId === row.materialId ? t('Selected') : t('Choose')}</button></li>)}</ul>
      : <Empty title={t('No materials found')} icon="inventory2" />)}
    {materials.data && <Pager page={materials.data.page} onPage={setPage} label={t('Catalog pages')} />}
  </section>
}
