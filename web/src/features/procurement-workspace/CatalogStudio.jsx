import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import { createCatalogApi } from '../material-management/catalogApi.js'
import { catalogWriteError, categoryCreatePayload, categoryDraft, categoryPatchPayload, materialCreatePayload, materialDraft, materialPatchPayload } from '../material-management/catalogFormModel.js'
import { CatalogValidationError } from '../material-management/catalogValidation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/PageChrome.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Drawer, Empty, Failure, KeyValue, Loading, Notice, Pager, Pill, Segmented } from '../manager-workspace/ManagerKit.jsx'
import { CardMedia, PhotoHero } from './ProcurementKit.jsx'

const pageSize = 12
const sorts = { 'name-asc': ['name', 'asc'], 'name-desc': ['name', 'desc'], category: ['categoryName', 'asc'] }
const sessionAware = onSessionExpired => error => { if (error?.status === 401) onSessionExpired?.() }

/** PO-02 · Material Catalog Management. Every save uses the existing authorized catalog API and its revisions. */
export function CatalogStudio({ onSessionExpired }) {
  const api = useMemo(() => createCatalogApi(), [])
  const [category, setCategory] = useState(null); const [draft, setDraft] = useState(''); const [search, setSearch] = useState('')
  const [sort, setSort] = useState('name-asc'); const [view, setView] = useState('GRID'); const [page, setPage] = useState(1)
  const [detail, setDetail] = useState(null); const [editor, setEditor] = useState(null); const [categoriesOpen, setCategoriesOpen] = useState(false)
  const [notice, setNotice] = useState(''); const [revision, setRevision] = useState(0)
  const searchId = useId(); const sortId = useId()
  usePageTrail([{ workspace: true }, { label: t('Material Catalog') }])
  const failed = useMemo(() => sessionAware(onSessionExpired), [onSessionExpired])
  const categories = useProjectRead(useCallback(async signal => {
    const rows = []; let number = 1; let result
    do { result = await api.listCategories({ page: number, pageSize: 100, sort: 'name', direction: 'asc' }, signal); rows.push(...result.data); number += 1 }
    while (number <= result.page.totalPages && number <= 20)
    return rows
  }, [api]), null, failed, revision)
  const materials = useProjectRead(useCallback(signal => {
    const [field, direction] = sorts[sort]
    return api.listMaterials({ search, materialCategoryId: category, page, pageSize, sort: field, direction }, signal)
  }, [api, search, category, page, sort]), null, failed, revision)
  const choose = value => { setCategory(value === 'ALL' ? null : value); setPage(1) }
  const optionsReady = categories.status === 'ready' && categories.data.length > 0

  function saved(kind, mode, result) {
    setEditor(null)
    setNotice(kind === 'material' ? (mode === 'create' ? t('Material created successfully.') : t('Material updated successfully.')) : (mode === 'create' ? t('Category created successfully.') : t('Category updated successfully.')))
    if (kind === 'material') setDetail({ status: 'ready', resource: result.resource, etag: result.etag })
    setRevision(value => value + 1)
  }

  return <div className="aw-page">
    <TopbarActions>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setNotice(''); setCategoriesOpen(true) }}><Symbol name="layers" size={16} /><span>{t('Manage categories')}</span></button>
      <button type="button" className="aw-btn aw-btn--primary" disabled={!optionsReady} onClick={() => { setNotice(''); setEditor({ kind: 'material', mode: 'create' }) }}><Symbol name="add" size={16} /><span>{t('Create material')}</span></button>
    </TopbarActions>
    <PhotoHero image="materialSamples" titleId="po-catalog-title" eyebrow={t('Shared reference data')} title={t('Material Catalog')}
      lede={t('Maintain the shared construction materials, default units and specifications used by requests, RFQs and orders across BuildPro.')}
      caption={materials.data && <strong>{t('{count} matching materials', { count: formatNumber(materials.data.page.totalItems) })}</strong>}>
      <ul className="aw-feature-list"><li><Symbol name="checkCircle" size={18} />{t('Procurement management')}</li><li><Symbol name="lock" size={18} />{t('Materials used by procurement records cannot be changed.')}</li></ul>
    </PhotoHero>
    {notice && <Notice tone="success">{notice}</Notice>}
    {categories.status === 'error' && <Notice tone="warning" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={categories.reload}>{t('Retry category options')}</button>}>{t('Category choices are temporarily unavailable. Material filtering and material changes are disabled.')}</Notice>}
    {categories.status === 'ready' && !categories.data.length && <Notice tone="info">{t('No material categories are available. Create a category before creating or editing materials.')}</Notice>}
    <section className="aw-toolbar" aria-label={t('Catalog filters')}>
      <form className="aw-search aw-search--grow" role="search" onSubmit={event => { event.preventDefault(); setSearch(draft.trim()); setPage(1) }}>
        <label htmlFor={searchId} className="sr-only">{t('Search materials')}</label><Symbol name="search" size={18} />
        <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search materials by name or specification…')} onChange={event => setDraft(event.target.value)} />
        <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
      </form>
      <div className="aw-field aw-field--inline"><label htmlFor={sortId}>{t('Sort')}</label>
        <select id={sortId} value={sort} onChange={event => { setSort(event.target.value); setPage(1) }}>
          <option value="name-asc">{t('Name (A–Z)')}</option><option value="name-desc">{t('Name (Z–A)')}</option><option value="category">{t('Category')}</option></select></div>
      <Segmented label={t('Catalog view')} value={view} onChange={setView} options={[{ value: 'GRID', label: t('Gallery'), icon: 'gridView' }, { value: 'LIST', label: t('Compact List'), icon: 'viewList' }]} />
      {categories.data && <Chips className="aw-toolbar__chips" label={t('Filter by category')} value={category ?? 'ALL'} onChange={choose}
        options={[{ value: 'ALL', label: t('All categories') }, ...categories.data.map(row => ({ value: row.materialCategoryId, label: row.name }))]} />}
    </section>
    {materials.status === 'loading' && <Loading label={t('materials')} />}
    {materials.status === 'error' && <Failure error={materials.error} onRetry={materials.reload} />}
    {materials.status === 'ready' && (!materials.data.data.length
      ? <Empty title={t('No materials found')} message={t('No materials match the current filters.')} icon="inventory2" />
      : view === 'GRID'
        ? <ul className="aw-gallery aw-gallery--4" aria-label={t('Materials')}>{materials.data.data.map(row => <li key={row.materialId}>
          <article className="aw-card pcw-card">
            <CardMedia><MaterialPhoto id={row.materialId} category={row.materialCategoryName} name={row.name} sizes="(max-width: 760px) 100vw, 25vw" /></CardMedia>
            <div className="pcw-card__body"><Pill tone="info">{row.materialCategoryName}</Pill><h3><bdi>{row.name}</bdi></h3>
              <p className="aw-muted aw-small aw-clamp">{row.specification ? <bdi>{row.specification}</bdi> : t('No specification provided')}</p></div>
            <div className="pcw-card__foot"><span className="aw-mono aw-small">{row.defaultUnit}</span>
              <button type="button" className="aw-text-btn" onClick={() => setDetail({ status: 'summary', resource: row })} aria-label={t('View details for {name}', { name: row.name })}>{t('View details')}</button></div>
          </article></li>)}</ul>
        : <div className="aw-table-wrap"><table className="aw-table">
          <caption className="sr-only">{t('Materials')}</caption>
          <thead><tr><th scope="col">{t('Material')}</th><th scope="col">{t('Category')}</th><th scope="col">{t('Default unit')}</th><th scope="col" className="aw-end">{t('Details')}</th></tr></thead>
          <tbody>{materials.data.data.map(row => <tr key={row.materialId}>
            <td><span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto id={row.materialId} category={row.materialCategoryName} name={row.name} sizes="56px" /></span><span className="aw-strong"><bdi>{row.name}</bdi></span></span></td>
            <td>{row.materialCategoryName}</td><td className="aw-mono">{row.defaultUnit}</td>
            <td className="aw-end"><button type="button" className="aw-text-btn" onClick={() => setDetail({ status: 'summary', resource: row })} aria-label={t('View details for {name}', { name: row.name })}>{t('View')}</button></td>
          </tr>)}</tbody></table></div>)}
    {materials.data && <footer className="aw-pager-row"><span className="aw-small aw-muted">{t('{count} matching materials', { count: formatNumber(materials.data.page.totalItems) })}</span>
      <Pager page={materials.data.page} onPage={setPage} label={t('Catalog pages')} /></footer>}
    {detail && !editor && <MaterialDetail api={api} detail={detail} canEdit={optionsReady} onSessionExpired={onSessionExpired} onClose={() => setDetail(null)}
      onEdit={value => setEditor({ kind: 'material', mode: 'edit', resource: value.resource, etag: value.etag })} />}
    {editor && <CatalogForm api={api} editor={editor} categories={categories.data ?? []} onSessionExpired={onSessionExpired}
      onClose={() => setEditor(null)} onSaved={saved} />}
    {categoriesOpen && !editor && <CategoryDrawer api={api} categories={categories} onClose={() => setCategoriesOpen(false)} onSessionExpired={onSessionExpired}
      onEdit={value => setEditor({ kind: 'category', mode: value ? 'edit' : 'create', resource: value?.resource, etag: value?.etag, returnTo: 'categories' })} />}
  </div>
}

function MaterialDetail({ api, detail, canEdit, onClose, onEdit, onSessionExpired }) {
  const failed = useMemo(() => sessionAware(onSessionExpired), [onSessionExpired])
  const read = useProjectRead(useCallback(signal => api.getMaterial(detail.resource.materialId, signal), [api, detail.resource.materialId]),
    detail.status === 'ready' ? { resource: detail.resource, etag: detail.etag } : null, failed)
  const value = read.data?.resource ?? detail.resource
  return <Drawer kicker={t('Catalog detail')} title={<bdi>{value.name}</bdi>} onClose={onClose}
    footer={<>{read.data && <button type="button" className="aw-btn aw-btn--primary" disabled={!canEdit} onClick={() => onEdit(read.data)}><Symbol name="edit" size={16} /><span>{t('Edit')}</span></button>}
      <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close details')}</button></>}>
    <div className="aw-photo aw-photo--tall"><MaterialPhoto id={value.materialId} category={value.materialCategoryName} name={value.name} sizes="(max-width: 600px) 100vw, 480px"
      badge={<figcaption>{t('Illustrative image')}</figcaption>} /></div>
    <RecordImage kind="materials" id={value.materialId} edit hidePicture onChanged={read.reload} />
    {read.status === 'loading' && <Loading label={t('details')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    <dl className="aw-facts">
      <KeyValue label={t('Category')}>{value.materialCategoryName}</KeyValue>
      <KeyValue label={t('Default unit')} mono>{value.defaultUnit}</KeyValue>
    </dl>
    <h3 className="aw-section-title">{t('Specification')}</h3>
    <p className="aw-reading">{value.specification ? <bdi>{value.specification}</bdi> : t('No specification provided')}</p>
    <p className="aw-small aw-muted">{t('Materials already used by procurement records keep their recorded details; the server rejects changes to them.')}</p>
  </Drawer>
}

function CatalogForm({ api, editor, categories, onClose, onSaved, onSessionExpired }) {
  const isMaterial = editor.kind === 'material'; const isEdit = editor.mode === 'edit'
  const [current, setCurrent] = useState(editor.resource ?? null); const [etag, setEtag] = useState(editor.etag ?? null)
  const [draft, setDraft] = useState(() => isMaterial ? materialDraft(editor.resource) : categoryDraft(editor.resource))
  const [pending, setPending] = useState(false); const [error, setError] = useState(null); const [refreshed, setRefreshed] = useState(false)
  const request = useRef(null); const ids = { category: useId(), name: useId(), unit: useId(), specification: useId() }
  useEffect(() => () => request.current?.abort(), [])
  const update = (field, value) => { setDraft(previous => ({ ...previous, [field]: value })); setError(previous => previous?.fields?.[field] ? { ...previous, fields: { ...previous.fields, [field]: undefined } } : previous) }
  const begin = () => { request.current?.abort(); request.current = new AbortController(); return request.current.signal }
  const fail = caught => { const safe = catalogWriteError(caught); setError(safe); if (safe.kind === 'session') onSessionExpired?.() }

  async function submit(event) {
    event.preventDefault()
    if (pending) return
    let payload
    try {
      payload = isEdit ? (isMaterial ? materialPatchPayload(draft, current) : categoryPatchPayload(draft, current)) : (isMaterial ? materialCreatePayload(draft) : categoryCreatePayload(draft))
    } catch (caught) {
      const fields = caught instanceof CatalogValidationError ? caught.errors : {}
      setError({ kind: 'validation', message: fields.request ?? 'Review the highlighted catalog values.', fields }); return
    }
    setPending(true); setError(null); setRefreshed(false)
    const signal = begin()
    try {
      const result = isEdit
        ? (isMaterial ? await api.patchMaterial(current.materialId, payload, etag, current, signal) : await api.patchCategory(current.materialCategoryId, payload, etag, current, signal))
        : (isMaterial ? await api.createMaterial(payload, signal) : await api.createCategory(payload, signal))
      if (!signal.aborted) onSaved(editor.kind, editor.mode, result)
    } catch (caught) { if (!signal.aborted) fail(caught) } finally { if (!signal.aborted) setPending(false) }
  }

  async function refresh() {
    setPending(true); setError(null)
    const signal = begin()
    try {
      const result = isMaterial ? await api.getMaterial(current.materialId, signal) : await api.getCategory(current.materialCategoryId, signal)
      if (!signal.aborted) { setCurrent(result.resource); setEtag(result.etag); setRefreshed(true) }
    } catch (caught) { if (!signal.aborted) fail(caught) } finally { if (!signal.aborted) setPending(false) }
  }

  const field = name => error?.fields?.[name]
  const title = isMaterial ? (isEdit ? t('Edit material') : t('Create material')) : (isEdit ? t('Edit category') : t('Create category'))
  return <Drawer kicker={t('Procurement management')} title={title} onClose={onClose} busy={pending} tone="dark"
    footer={<><button type="submit" form="pcw-catalog-form" className="aw-btn aw-btn--primary" disabled={pending || (isMaterial && !categories.length)}>{pending ? t('Saving…') : isEdit ? t('Save changes') : title}</button>
      <button type="button" className="aw-btn aw-btn--secondary" disabled={pending} onClick={onClose}>{t('Cancel')}</button></>}>
    {refreshed && <Notice tone="info">{t('The latest server version is loaded for comparison. Your unsaved input has been preserved.')}</Notice>}
    {error && <Notice tone="error" action={isEdit && ['stale', 'uncertain'].includes(error.kind) && <button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={pending} onClick={refresh}>{t('Refresh current version')}</button>}>
      <strong>{t('Unable to save')}</strong> · {t(error.message)}</Notice>}
    <form id="pcw-catalog-form" className="aw-form" onSubmit={submit} noValidate aria-busy={pending}>
      {isMaterial && <div className="aw-field"><label htmlFor={ids.category}>{t('Category')}</label>
        <select id={ids.category} value={draft.materialCategoryId} disabled={pending || !categories.length} aria-invalid={Boolean(field('materialCategoryId'))} onChange={event => update('materialCategoryId', event.target.value)}>
          <option value="">{t('Select a category')}</option>{categories.map(row => <option key={row.materialCategoryId} value={row.materialCategoryId}>{row.name}</option>)}</select>
        {field('materialCategoryId') && <span className="aw-field-error">{t(field('materialCategoryId'))}</span>}</div>}
      <div className="aw-field"><label htmlFor={ids.name}>{isMaterial ? t('Material name') : t('Category name')}</label>
        <input id={ids.name} value={draft.name} disabled={pending} aria-invalid={Boolean(field('name'))} onChange={event => update('name', event.target.value)} />
        {field('name') && <span className="aw-field-error">{t(field('name'))}</span>}</div>
      {isMaterial && <>
        <div className="aw-field"><label htmlFor={ids.unit}>{t('Default unit')}</label>
          <input id={ids.unit} value={draft.defaultUnit} disabled={pending} aria-invalid={Boolean(field('defaultUnit'))} onChange={event => update('defaultUnit', event.target.value)} />
          {field('defaultUnit') && <span className="aw-field-error">{t(field('defaultUnit'))}</span>}</div>
        <div className="aw-field"><label htmlFor={ids.specification}>{t('Specification')} <span className="aw-muted">{t('Optional')}</span></label>
          <textarea id={ids.specification} rows={5} value={draft.specification} disabled={pending} aria-invalid={Boolean(field('specification'))} onChange={event => update('specification', event.target.value)} />
          {field('specification') && <span className="aw-field-error">{t(field('specification'))}</span>}</div>
      </>}
    </form>
    {isEdit && <p className="aw-small aw-muted">{t('Records already used by procurement records cannot be changed; the server keeps their recorded details.')}</p>}
  </Drawer>
}

function CategoryDrawer({ api, categories, onClose, onEdit, onSessionExpired }) {
  const [loading, setLoading] = useState(''); const [error, setError] = useState(null)
  const request = useRef(null)
  useEffect(() => () => request.current?.abort(), [])
  async function edit(row) {
    request.current?.abort(); const controller = new AbortController(); request.current = controller
    setLoading(row.materialCategoryId); setError(null)
    try { const result = await api.getCategory(row.materialCategoryId, controller.signal); if (!controller.signal.aborted) onEdit(result) }
    catch (caught) { if (!controller.signal.aborted) { const safe = catalogWriteError(caught); setError(safe); if (safe.kind === 'session') onSessionExpired?.() } }
    finally { if (!controller.signal.aborted) setLoading('') }
  }
  return <Drawer kicker={t('Procurement management')} title={t('Material Categories')} onClose={onClose}
    footer={<><button type="button" className="aw-btn aw-btn--primary" onClick={() => onEdit(null)}><Symbol name="add" size={16} /><span>{t('Create category')}</span></button>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close')}</button></>}>
    <p className="aw-small aw-muted">{t('Categories can be created and renamed. Categories already used by procurement records cannot be renamed, and deletion is not available.')}</p>
    {error && <Notice tone="error">{t(error.message)}</Notice>}
    {categories.status === 'loading' && <Loading label={t('categories')} />}
    {categories.status === 'error' && <Failure error={categories.error} onRetry={categories.reload} />}
    {categories.data && (categories.data.length ? <ul className="pcw-rows">{categories.data.map(row => <li key={row.materialCategoryId} className="pcw-row">
      <span className="pcw-row__main"><Symbol name="layers" size={18} /><span className="aw-strong"><bdi>{row.name}</bdi></span></span>
      <button type="button" className="aw-text-btn" disabled={Boolean(loading)} onClick={() => edit(row)} aria-label={t('Rename category {name}', { name: row.name })}>
        {loading === row.materialCategoryId ? t('Loading…') : t('Rename')}</button></li>)}</ul>
      : <Empty title={t('No categories yet.')} icon="layers" />)}
  </Drawer>
}
