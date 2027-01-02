import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useEffect, useId, useMemo, useState } from 'react'
import { createCatalogApi } from '../material-management/catalogApi.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/PageChrome.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Drawer, Empty, Eyebrow, Failure, Loading, Pager, Pill, Segmented } from './ManagerKit.jsx'

const sorts = { 'name-asc': ['name', 'asc'], 'name-desc': ['name', 'desc'], category: ['categoryName', 'asc'] }
const pageSize = 12
const showcaseLimit = 8
const safe = error => error?.status === 401 ? Object.assign(new Error('Your session has ended. Sign in again.'), { status: 401 }) : error

/** SIGNATURE-05 · Material Catalog (read-only reference for Managers; no catalog management controls). */
export function CatalogAtelier({ onSessionExpired }) {
  const api = useMemo(() => createCatalogApi(), [])
  const [category, setCategory] = useState(null); const [draft, setDraft] = useState(''); const [search, setSearch] = useState('')
  const [sort, setSort] = useState('name-asc'); const [view, setView] = useState('GRID'); const [page, setPage] = useState(1); const [open, setOpen] = useState(null)
  const searchId = useId(); const sortId = useId()
  usePageTrail([{ label: t('The Architectural Materials Atelier') }])
  const failed = useCallback(error => { if (error?.status === 401) onSessionExpired?.() }, [onSessionExpired])
  const categories = useProjectRead(useCallback(async signal => {
    const rows = []; let number = 1; let result
    do { result = await api.listCategories({ page: number, pageSize: 100, sort: 'name', direction: 'asc' }, signal); rows.push(...result.data); number += 1 }
    while (number <= result.page.totalPages && number <= 5)
    return rows
  }, [api]), null, failed)
  const materials = useProjectRead(useCallback(signal => {
    const [field, direction] = sorts[sort]
    return api.listMaterials({ search, materialCategoryId: category, page, pageSize, sort: field, direction }, signal).catch(error => { throw safe(error) })
  }, [api, search, category, page, sort]), null, failed)
  const counts = useCategoryCounts(api, categories.data)
  const choose = value => { setCategory(value === 'ALL' ? null : value); setPage(1) }
  const total = materials.data?.page.totalItems
  const allCount = counts?.ALL

  return <div className="aw-page">
    <TopbarActions><Pill tone="neutral">{t('Read-only reference')}</Pill>{total !== undefined && <span className="aw-mono aw-muted aw-small">{t('{count} matching materials', { count: formatNumber(total) })}</span>}</TopbarActions>
    <section className="aw-split aw-split--7-5 aw-atelier-hero" aria-labelledby="catalog-title">
      <div className="aw-banner aw-banner--plain">
        <div className="aw-banner__text"><Eyebrow>{t('Approved Specification Library')}</Eyebrow>
          <h1 id="catalog-title" tabIndex={-1}>{t('Material Catalog')}</h1>
          <p className="aw-lede">{t('Standardized construction materials, measurement units and technical specifications available for project tasks and material requests.')}</p>
          <ul className="aw-feature-list"><li><Symbol name="checkCircle" size={18} />{t('Centrally maintained directory')}</li><li><Symbol name="layers" size={18} />{t('Standardized units only')}</li></ul></div>
      </div>
      <figure className="aw-photo aw-photo--tall"><ArchitecturalImage name="skylineTower" priority decorative sizes="(max-width: 1024px) 100vw, 40vw" /><figcaption>{t('Illustrative context')}</figcaption></figure>
    </section>
    <section aria-labelledby="disciplines-title">
      <header className="aw-section-head"><h2 id="disciplines-title">{t('Explore by Material Discipline')}</h2>
        {category && <button type="button" className="aw-text-btn" onClick={() => choose('ALL')}>{t('Reset filter')}</button>}</header>
      {categories.status === 'loading' && <Loading label={t('categories')} />}
      {categories.status === 'error' && <Failure error={categories.error} onRetry={categories.reload} />}
      {categories.data && (categories.data.length ? <ul className="aw-tiles">{categories.data.slice(0, showcaseLimit).map((row, index) => <li key={row.materialCategoryId} className={index < 3 ? 'aw-tiles__wide' : ''}>
        <button type="button" className="aw-tile" aria-pressed={category === row.materialCategoryId} onClick={() => choose(category === row.materialCategoryId ? 'ALL' : row.materialCategoryId)}>
          <span className="aw-tile__index aw-mono" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span>
          <span className="aw-tile__name"><bdi>{row.name}</bdi></span>
          <span className="aw-tile__count aw-mono">{counts?.[row.materialCategoryId] === undefined ? '—' : t('{count} materials', { count: formatNumber(counts[row.materialCategoryId]) })}</span>
        </button></li>)}</ul> : <Empty title={t('No categories yet.')} icon="layers" />)}
    </section>
    <section className="aw-toolbar" aria-label={t('Catalog filters')}>
      <form className="aw-search aw-search--grow" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
        <label htmlFor={searchId} className="sr-only">{t('Search materials by name or specification')}</label><Symbol name="search" size={18} />
        <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search materials by name or specification…')} onChange={event => setDraft(event.target.value)} />
        <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
      </form>
      <div className="aw-field aw-field--inline"><label htmlFor={sortId}>{t('Sort')}</label>
        <select id={sortId} value={sort} onChange={event => { setSort(event.target.value); setPage(1) }}>
          <option value="name-asc">{t('Name (A–Z)')}</option><option value="name-desc">{t('Name (Z–A)')}</option><option value="category">{t('Category')}</option></select></div>
      <Segmented label={t('Catalog view')} value={view} onChange={setView} options={[{ value: 'GRID', label: t('Gallery'), icon: 'gridView' }, { value: 'LIST', label: t('Compact List'), icon: 'viewList' }]} />
      {categories.data && <Chips className="aw-toolbar__chips" label={t('Filter by category')} value={category ?? 'ALL'} onChange={choose} options={[
        { value: 'ALL', label: t('All disciplines'), count: allCount },
        ...categories.data.map(row => ({ value: row.materialCategoryId, label: row.name, count: counts?.[row.materialCategoryId] }))]} />}
    </section>
    {materials.status === 'loading' && <Loading label={t('materials')} />}
    {materials.status === 'error' && <Failure error={materials.error} onRetry={materials.reload} />}
    {materials.status === 'ready' && (!materials.data.data.length
      ? <Empty title={t('No materials found')} message={t('Try clearing your search term or switching back to all material disciplines.')} icon="inventory2" />
      : view === 'GRID'
        ? <ul className="aw-gallery aw-gallery--4" aria-label={t('Materials')}>{materials.data.data.map(row => <li key={row.materialId}>
          <article className="aw-card aw-material">
            <div className="aw-material__plate" aria-hidden="true"><Symbol name="layers" size={28} /><span className="aw-mono">{row.defaultUnit}</span></div>
            <div className="aw-material__body"><Pill tone="info">{row.materialCategoryName}</Pill>
              <h3><bdi>{row.name}</bdi></h3>
              <p className="aw-muted aw-small aw-clamp">{row.specification ? <bdi>{row.specification}</bdi> : t('No specification recorded.')}</p></div>
            <button type="button" className="aw-text-btn" onClick={() => setOpen(row)} aria-label={t('View specification for {name}', { name: row.name })}>
              <span>{t('View Specification')}</span><Symbol name="arrowForward" size={16} /></button>
          </article></li>)}</ul>
        : <div className="aw-table-wrap"><table className="aw-table">
          <caption className="sr-only">{t('Materials')}</caption>
          <thead><tr><th scope="col">{t('Material Name')}</th><th scope="col">{t('Category')}</th><th scope="col">{t('Unit')}</th><th scope="col" className="aw-end">{t('Details')}</th></tr></thead>
          <tbody>{materials.data.data.map(row => <tr key={row.materialId}>
            <td><p className="aw-strong"><bdi>{row.name}</bdi></p>{row.specification && <p className="aw-muted aw-small aw-clamp"><bdi>{row.specification}</bdi></p>}</td>
            <td>{row.materialCategoryName}</td><td className="aw-mono">{row.defaultUnit}</td>
            <td className="aw-end"><button type="button" className="aw-text-btn" onClick={() => setOpen(row)} aria-label={t('View specification for {name}', { name: row.name })}>{t('View')}</button></td>
          </tr>)}</tbody></table></div>)}
    {materials.data && <footer className="aw-pager-row"><span className="aw-small aw-muted">{materials.data.page.totalItems
      ? t('Showing {from}–{to} of {total} materials', { from: (page - 1) * pageSize + 1, to: Math.min(page * pageSize, materials.data.page.totalItems), total: materials.data.page.totalItems })
      : t('No materials match the current filter')}</span>
      <Pager page={materials.data.page} onPage={setPage} label={t('Catalog pagination')} /></footer>}
    {open && <Drawer kicker={t('Technical Specification')} title={<bdi>{open.name}</bdi>} onClose={() => setOpen(null)}
      footer={<button type="button" className="aw-btn aw-btn--secondary" onClick={() => setOpen(null)}>{t('Close')}</button>}>
      <RecordImage kind="materials" id={open.materialId} className="bp-record-photo" alt={t('Material image')} />
      <dl className="aw-facts">
        <div className="aw-kv"><dt>{t('Category')}</dt><dd>{open.materialCategoryName}</dd></div>
        <div className="aw-kv"><dt>{t('Standard unit')}</dt><dd className="aw-mono">{open.defaultUnit}</dd></div>
      </dl>
      <h3 className="aw-section-title">{t('Specification notes')}</h3>
      <p className="aw-reading">{open.specification ? <bdi>{open.specification}</bdi> : t('No specification recorded.')}</p>
      <p className="aw-small aw-muted">{t('Catalog entries are centrally maintained. Managers reference these approved specifications when assigning task material requirements or reviewing RFQs.')}</p>
    </Drawer>}
  </div>
}

/** Exact material counts per category (first showcase categories only) and overall, from single-row list pages. */
function useCategoryCounts(api, categories) {
  const [counts, setCounts] = useState(null)
  useEffect(() => {
    if (!categories) return undefined
    const controller = new AbortController()
    const count = materialCategoryId => api.listMaterials({ materialCategoryId, page: 1, pageSize: 1, sort: 'name', direction: 'asc' }, controller.signal).then(result => result.page.totalItems)
    Promise.all([count(null).then(value => ['ALL', value]), ...categories.slice(0, showcaseLimit).map(row => count(row.materialCategoryId).then(value => [row.materialCategoryId, value]))])
      .then(entries => { if (!controller.signal.aborted) setCounts(Object.fromEntries(entries)) }, () => { if (!controller.signal.aborted) setCounts(null) })
    return () => controller.abort()
  }, [api, categories])
  return counts
}
