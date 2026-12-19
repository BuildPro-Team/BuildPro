import { useCallback, useId, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { supplierMessage } from '../supplier-catalog/supplierApi.js'
import { availabilityLabel, supplierRoot } from '../supplier-catalog/supplierValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { MaterialPhoto, SupplierCoverImage, IllustrativeLabel } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Dialog, Empty, Failure, Loading, Notice, Pager, Pill, Segmented } from '../manager-workspace/ManagerKit.jsx'
import { CardMedia, PhotoHero } from './ProcurementKit.jsx'
import { availabilityTones } from './procurementModel.js'

const pageSize = 12
// Supplier errors carry a code mapped by supplierMessage; expose them in the Failure shape used by the kit.
const safe = error => Object.assign(new Error(supplierMessage(error)), { status: error?.status })

function useCategories(catalog) {
  return useProjectRead(useCallback(async signal => {
    const rows = []; let number = 1; let result
    do { result = await catalog.listCategories({ page: number, pageSize: 100, sort: 'name', direction: 'asc' }, signal); rows.push(...result.data); number += 1 }
    while (number <= result.page.totalPages && number <= 20)
    return rows
  }, [catalog]))
}

/** PO-03 · Supplier Discovery. Lists only active, discoverable supplier profiles returned by the directory API. */
export function SupplierDiscovery({ api, catalog }) {
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState(''); const [category, setCategory] = useState(null)
  const [page, setPage] = useState(1); const [view, setView] = useState('GRID')
  const searchId = useId()
  usePageTrail([{ workspace: true }, { label: t('Supplier Discovery') }])
  const categories = useCategories(catalog)
  const directory = useProjectRead(useCallback(signal => api.directory({ search, materialCategoryId: category, page, pageSize }, signal).catch(error => { throw safe(error) }),
    [api, search, category, page]))

  return <div className="aw-page">
    <PhotoHero image="distributionCentre" titleId="po-suppliers-title" eyebrow={t('Supplier network')} title={t('Supplier Discovery')}
      lede={t('Browse active suppliers and the catalog materials they list. Availability is a supplier indication, not a stock quantity or commercial commitment.')}
      caption={directory.data && <strong>{t('{count} active suppliers match', { count: formatNumber(directory.data.page.totalItems) })}</strong>} />
    <section className="aw-toolbar" aria-label={t('Supplier filters')}>
      <form className="aw-search aw-search--grow" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
        <label htmlFor={searchId} className="sr-only">{t('Search supplier names')}</label><Symbol name="search" size={18} />
        <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search supplier names…')} onChange={event => setDraft(event.target.value)} />
        <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
      </form>
      <Segmented label={t('Directory view')} value={view} onChange={setView} options={[{ value: 'GRID', label: t('Gallery'), icon: 'gridView' }, { value: 'LIST', label: t('Compact List'), icon: 'viewList' }]} />
      {categories.data && <Chips className="aw-toolbar__chips" label={t('Suppliers listing a category')} value={category ?? 'ALL'} onChange={value => { setCategory(value === 'ALL' ? null : value); setPage(1) }}
        options={[{ value: 'ALL', label: t('All categories') }, ...categories.data.map(row => ({ value: row.materialCategoryId, label: row.name }))]} />}
    </section>
    {categories.status === 'error' && <Notice tone="warning">{t('Category filters are temporarily unavailable.')}</Notice>}
    {directory.status === 'loading' && <Loading label={t('suppliers')} />}
    {directory.status === 'error' && <Failure error={directory.error} onRetry={directory.reload} />}
    {directory.data && (!directory.data.data.length ? <Empty title={t('No suppliers match these filters.')} icon="storefront" />
      : view === 'GRID' ? <ul className="aw-gallery aw-gallery--3" aria-label={t('Suppliers')}>{directory.data.data.map(row => <li key={row.supplierId}>
        <article className="aw-card pcw-card">
          <CardMedia><SupplierCoverImage supplierId={row.supplierId} sizes="(max-width: 760px) 100vw, 33vw" /></CardMedia>
          <div className="pcw-card__body"><Pill tone="success">{t('Active supplier')}</Pill><h3><bdi>{row.companyName}</bdi></h3></div>
          <div className="pcw-card__foot"><a className="aw-text-link" href={`${supplierRoot}/${row.supplierId}`} onClick={followLink}
            aria-label={t('Open supplier profile for {name}', { name: row.companyName })}>{t('View profile & materials')}</a></div>
        </article></li>)}</ul>
        : <ul className="pcw-rows" aria-label={t('Suppliers')}>{directory.data.data.map(row => <li key={row.supplierId} className="pcw-row">
          <span className="pcw-row__main"><Avatar name={row.companyName} /><span className="aw-strong"><bdi>{row.companyName}</bdi></span></span>
          <a className="aw-text-link" href={`${supplierRoot}/${row.supplierId}`} onClick={followLink} aria-label={t('Open supplier profile for {name}', { name: row.companyName })}>{t('View profile & materials')}</a>
        </li>)}</ul>)}
    {directory.data && <footer className="aw-pager-row"><span className="aw-small aw-muted">{t('{count} active suppliers match', { count: formatNumber(directory.data.page.totalItems) })}</span>
      <Pager page={directory.data.page} onPage={setPage} label={t('Supplier pages')} /></footer>}
  </div>
}

const availabilityOptions = ['ALL', 'AVAILABLE', 'UNAVAILABLE', 'UNSPECIFIED']

/** PO-04 · Supplier Profile & Materials, with contextual navigation into RFQ preparation for one Project. */
export function SupplierProfile({ api, catalog, projects, supplierId }) {
  const [availability, setAvailability] = useState('ALL'); const [category, setCategory] = useState(null)
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState(''); const [page, setPage] = useState(1); const [choosing, setChoosing] = useState(false)
  const searchId = useId()
  const profile = useProjectRead(useCallback(signal => api.buyerProfile(supplierId, signal).catch(error => { throw safe(error) }), [api, supplierId]))
  usePageTrail([{ workspace: true }, { label: t('Supplier Discovery'), href: supplierRoot }, { label: profile.data?.companyName ?? t('Supplier details') }])
  const categories = useCategories(catalog)
  const listings = useProjectRead(useCallback(signal => api.buyerListings(supplierId, {
    search, materialCategoryId: category, availabilityStatus: availability === 'ALL' ? undefined : availability, page, pageSize,
  }, signal).catch(error => { throw safe(error) }), [api, supplierId, search, category, availability, page]))

  if (profile.status === 'loading') return <div className="aw-page"><Loading label={t('supplier details')} /></div>
  if (profile.status === 'error') return <div className="aw-page"><a className="aw-text-link" href={supplierRoot} onClick={followLink}>{t('Back to suppliers')}</a><Failure error={profile.error} onRetry={profile.reload} /></div>
  const supplier = profile.data
  return <div className="aw-page">
    <TopbarActions><a className="aw-btn aw-btn--secondary" href={supplierRoot} onClick={followLink}><Symbol name="arrowBack" size={16} /><span>{t('Back to suppliers')}</span></a></TopbarActions>
    <section className="pcw-cover" aria-labelledby="po-supplier-title">
      <SupplierCoverImage supplierId={supplier.supplierId} priority sizes="100vw" />
      <div className="pcw-cover__body">
        <div className="pcw-cover__text"><IllustrativeLabel>{t('Illustrative cover — not the supplier’s facility')}</IllustrativeLabel>
          <h1 id="po-supplier-title" tabIndex={-1}><bdi>{supplier.companyName}</bdi></h1>
          <p className="pcw-on-dark">{t('Active supplier profile. Listed materials show the supplier’s availability indication only.')}</p></div>
        <button type="button" className="aw-btn aw-btn--accent" onClick={() => setChoosing(true)}><Symbol name="requestQuote" size={16} /><span>{t('Invite to an RFQ')}</span></button>
      </div>
    </section>
    <section className="aw-toolbar" aria-label={t('Listing filters')}>
      <form className="aw-search aw-search--grow" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
        <label htmlFor={searchId} className="sr-only">{t('Search material names')}</label><Symbol name="search" size={18} />
        <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search material names…')} onChange={event => setDraft(event.target.value)} />
        <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
      </form>
      <Chips label={t('Filter by availability')} value={availability} onChange={value => { setAvailability(value); setPage(1) }}
        options={availabilityOptions.map(value => ({ value, label: value === 'ALL' ? t('All availability') : t(availabilityLabel(value)) }))} />
      {categories.data && <Chips className="aw-toolbar__chips" label={t('Filter by category')} value={category ?? 'ALL'} onChange={value => { setCategory(value === 'ALL' ? null : value); setPage(1) }}
        options={[{ value: 'ALL', label: t('All categories') }, ...categories.data.map(row => ({ value: row.materialCategoryId, label: row.name }))]} />}
    </section>
    {listings.status === 'loading' && <Loading label={t('supplier materials')} />}
    {listings.status === 'error' && <Failure error={listings.error} onRetry={listings.reload} />}
    {listings.data && (listings.data.data.length ? <ul className="aw-gallery aw-gallery--4" aria-label={t('Supplier materials')}>{listings.data.data.map(row => <li key={row.materialId}>
      <article className="aw-card pcw-card">
        <CardMedia><MaterialPhoto kind="supplier-products" supplierId={supplierId} id={row.materialId} category={row.materialCategoryName} name={row.name} sizes="(max-width: 760px) 100vw, 25vw" /></CardMedia>
        <div className="pcw-card__body"><span className="aw-small aw-muted">{row.materialCategoryName}</span><h3><bdi>{row.name}</bdi></h3></div>
        <div className="pcw-card__foot"><span className="aw-mono aw-small">{row.defaultUnit}</span>
          <Pill tone={availabilityTones[row.availabilityStatus ?? 'UNSPECIFIED']}>{t(availabilityLabel(row.availabilityStatus))}</Pill></div>
      </article></li>)}</ul> : <Empty title={t('No supplier materials match these filters.')} icon="inventory2" />)}
    {listings.data && <footer className="aw-pager-row"><span className="aw-small aw-muted">{t('{count} listed materials match', { count: formatNumber(listings.data.page.totalItems) })}</span>
      <Pager page={listings.data.page} onPage={setPage} label={t('Listing pages')} /></footer>}
    {choosing && <ProjectChooser projects={projects} supplier={supplier} onClose={() => setChoosing(false)} />}
  </div>
}

/** Chooses the Project for a new RFQ draft; the builder pre-selects this supplier and the server validates on save. */
function ProjectChooser({ projects, supplier, onClose }) {
  const list = useProjectRead(useCallback(signal => projects.list({ pageSize: 100, status: 'ACTIVE' }, signal), [projects]))
  const [projectId, setProjectId] = useState(''); const selectId = useId()
  const go = () => navigate(`/projects/${projectId}/rfqs/new`, { state: { inviteSupplier: { supplierId: supplier.supplierId, companyName: supplier.companyName } } })
  return <Dialog title={t('Invite {name} to an RFQ', { name: supplier.companyName })} onCancel={onClose}
    actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={!projectId} onClick={go}>{t('Open RFQ Builder')}</button>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Cancel')}</button></>}>
    <p>{t('RFQs belong to one Project. Choose the Project whose approved demand this RFQ will source.')}</p>
    {list.status === 'loading' && <Loading label={t('Projects')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.data && (list.data.data.length ? <div className="aw-field"><label htmlFor={selectId}>{t('Project')}</label>
      <select id={selectId} value={projectId} onChange={event => setProjectId(event.target.value)}>
        <option value="">{t('Select a Project')}</option>{list.data.data.map(row => <option key={row.projectId} value={row.projectId}>{row.name}</option>)}</select></div>
      : <p className="aw-muted">{t('You are not assigned to an active Project yet.')}</p>)}
  </Dialog>
}
