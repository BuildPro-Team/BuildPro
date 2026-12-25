import { RecordImage } from '../../components/RecordImage.jsx'
import { useEffect, useRef, useState } from 'react'
import { nextTabIndex } from '../../components/tabKeys.js'
import { createCatalogApi } from './catalogApi.js'
import { CatalogEditor } from './CatalogEditor.jsx'
import { catalogErrorState, pageRange } from './catalogViewModel.js'
import './materialCatalog.css'
import { t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'

// Literal t() calls keep each saved-notice variant covered by the translation completeness test.
const savedNotices = {
  'material:create': () => t('Material created successfully.'),
  'material:edit': () => t('Material updated successfully.'),
  'category:create': () => t('Category created successfully.'),
  'category:edit': () => t('Category updated successfully.'),
}

const materialDefaults = { search: '', materialCategoryId: null, page: 1, pageSize: 25, sort: 'name', direction: 'asc' }
const categoryDefaults = { search: '', page: 1, pageSize: 25, sort: 'name', direction: 'asc' }

function useCatalogList(loader, query, revision, onSessionExpired) {
  const [state, setState] = useState({ status: 'loading', value: null, error: null })
  useEffect(() => {
    const controller = new AbortController()
    queueMicrotask(() => { if (!controller.signal.aborted) setState(previous => ({ status: 'loading', value: previous.value, error: null })) })
    void Promise.resolve().then(() => loader(query, controller.signal)).then(value => {
      if (!controller.signal.aborted) setState({ status: 'ready', value, error: null })
    }).catch(error => {
      if (controller.signal.aborted) return
      const safe = catalogErrorState(error)
      setState({ status: 'error', value: null, error: safe })
      if (safe.kind === 'session') onSessionExpired()
    })
    return () => controller.abort()
  }, [loader, onSessionExpired, query, revision])
  return state
}

function useCategoryOptions(api, revision, onSessionExpired) {
  const [state, setState] = useState({ status: 'loading', data: [], error: null })
  useEffect(() => {
    const controller = new AbortController()
    queueMicrotask(() => {
      if (!controller.signal.aborted) setState({ status: 'loading', data: [], error: null })
    })
    void (async () => {
      const query = { page: 1, pageSize: 100, sort: 'name', direction: 'asc' }
      const first = await api.listCategories(query, controller.signal)
      const expectedPages = first.page.totalItems === 0 ? 0 : Math.ceil(first.page.totalItems / first.page.size)
      if (first.page.totalPages !== expectedPages) throw new Error('Invalid category pagination metadata.')
      const complete = [...first.data]
      for (let page = 2; page <= first.page.totalPages; page += 1) {
        const next = await api.listCategories({ ...query, page }, controller.signal)
        if (next.page.number !== page || next.page.totalItems !== first.page.totalItems || next.page.totalPages !== first.page.totalPages) throw new Error('Inconsistent category pagination metadata.')
        complete.push(...next.data)
      }
      if (!controller.signal.aborted) setState({ status: 'ready', data: complete, error: null })
    })().catch(error => {
      if (controller.signal.aborted) return
      const safe = catalogErrorState(error)
      setState({ status: 'error', data: [], error: safe })
      if (safe.kind === 'session') onSessionExpired()
    })
    return () => controller.abort()
  }, [api, onSessionExpired, revision])
  return state
}

function Feedback({ state, onRetry, emptyTitle, emptyMessage }) {
  if (state.status === 'loading' && !state.value) return <div className="catalog-feedback" role="status"><span className="catalog-spinner" aria-hidden="true" /><h2>{t("Loading catalog")}</h2><p>{t("Please wait while the shared catalog is loaded.")}</p></div>
  if (state.status === 'error') return <div className={`catalog-feedback catalog-feedback--${state.error.kind}`} role={state.error.kind === 'denied' ? 'alert' : undefined}><h2>{t(state.error.title)}</h2><p>{t(state.error.message)}</p>{state.error.kind !== 'session' && <button className="catalog-button" type="button" onClick={onRetry}>{t("Try again")}</button>}</div>
  if (state.value?.data.length === 0) return <EmptyState as="h2" variant="search" title={t(emptyTitle)} message={t(emptyMessage)} />
  return null
}

function CategoryOptionsFeedback({ state, onRetry }) {
  if (state.status === 'loading') return <div className="catalog-options-status" role="status"><span className="catalog-spinner" aria-hidden="true" /><span>{t("Loading category choices…")}</span></div>
  if (state.status === 'error') return <div className="catalog-options-status catalog-options-status--error" role="alert"><span>{t("Category choices are temporarily unavailable. Material filtering and material changes are disabled.")}</span><button className="catalog-button catalog-button--quiet" type="button" onClick={onRetry}>{t("Retry category options")}</button></div>
  if (state.data.length === 0) return <div className="catalog-options-status"><span>{t("No material categories are available. Create a category before creating or editing materials.")}</span></div>
  return null
}

function Pagination({ page, onPage }) {
  const range = pageRange(page)
  return <nav className="catalog-pagination" aria-label={t("Catalog pages")}><button type="button" className="catalog-button catalog-button--quiet" disabled={page.number <= 1} onClick={() => onPage(page.number - 1)}>{t("Previous")}</button><span>{t('Page {page} of {total}', { page: range.current, total: range.total })}</span><button type="button" className="catalog-button catalog-button--quiet" disabled={page.totalPages === 0 || page.number >= page.totalPages} onClick={() => onPage(page.number + 1)}>{t("Next")}</button></nav>
}

function Detail({ canManage, detail, onClose, onEdit, onImageChanged }) {
  if (!detail) return null
  return <section className="catalog-detail" aria-labelledby="catalog-detail-title"><div className="catalog-detail__header"><div><span className="eyebrow">{t("Catalog detail")}</span><h2 id="catalog-detail-title">{detail.status === 'ready' ? detail.resource.name : t('Loading details')}</h2></div><div className="catalog-actions">{canManage && detail.status === 'ready' && <button className="catalog-button" type="button" onClick={event => onEdit(detail, event.currentTarget)}>{t("Edit")}</button>}<button className="catalog-button catalog-button--quiet" type="button" onClick={onClose}>{t("Close details")}</button></div></div>{detail.status === 'loading' && <p role="status">{t("Loading details…")}</p>}{detail.status === 'error' && <div role="alert"><strong>{t(detail.error.title)}</strong><p>{t(detail.error.message)}</p></div>}{detail.status === 'ready' && detail.kind === 'material' && <RecordImage kind="materials" id={detail.resource.materialId}
    className="bp-record-photo" alt={t('Material image')} edit={canManage} onChanged={() => onImageChanged(detail.resource.materialId)} />}{detail.status === 'ready' && detail.kind === 'material' && <dl className="catalog-detail__facts"><div><dt>{t("Category")}</dt><dd>{detail.resource.materialCategoryName}</dd></div><div><dt>{t("Default unit")}</dt><dd>{detail.resource.defaultUnit}</dd></div><div className="catalog-detail__wide"><dt>{t("Specification")}</dt><dd>{detail.resource.specification ?? t('No specification provided')}</dd></div></dl>}{detail.status === 'ready' && detail.kind === 'category' && <dl className="catalog-detail__facts"><div><dt>{t("Category name")}</dt><dd>{detail.resource.name}</dd></div></dl>}</section>
}

export function MaterialCatalogPage({ canManage, onSessionExpired }) {
  const [api] = useState(() => createCatalogApi())
  const [section, setSection] = useState('materials')
  const [materialsQuery, setMaterialsQuery] = useState(materialDefaults)
  const [categoriesQuery, setCategoriesQuery] = useState(categoryDefaults)
  const [materialSearch, setMaterialSearch] = useState('')
  const [categorySearch, setCategorySearch] = useState('')
  const [materialRevision, setMaterialRevision] = useState(0)
  const [categoryRevision, setCategoryRevision] = useState(0)
  const [categoryOptionsRevision, setCategoryOptionsRevision] = useState(0)
  const [detail, setDetail] = useState(null)
  const [editor, setEditor] = useState(null)
  const [notice, setNotice] = useState(null)
  const detailRequest = useRef(null)
  const editorOpener = useRef(null)
  const materials = useCatalogList(api.listMaterials, materialsQuery, materialRevision, onSessionExpired)
  const categories = useCatalogList(api.listCategories, categoriesQuery, categoryRevision, onSessionExpired)
  const categoryOptions = useCategoryOptions(api, categoryOptionsRevision, onSessionExpired)

  useEffect(() => () => detailRequest.current?.abort(), [])

  function closeDetail() {
    detailRequest.current?.abort()
    detailRequest.current = null
    setDetail(null)
  }

  async function openDetail(kind, id) {
    detailRequest.current?.abort()
    const controller = new AbortController()
    detailRequest.current = controller
    setDetail({ kind, status: 'loading' })
    try {
      const result = kind === 'material' ? await api.getMaterial(id, controller.signal) : await api.getCategory(id, controller.signal)
      if (!controller.signal.aborted) setDetail({ kind, status: 'ready', resource: result.resource, etag: result.etag })
    } catch (error) {
      if (controller.signal.aborted) return
      const safe = catalogErrorState(error)
      setDetail({ kind, status: 'error', error: safe })
      if (safe.kind === 'session') onSessionExpired()
    }
  }

  function restoreEditorFocus() {
    const target = editorOpener.current
    editorOpener.current = null
    requestAnimationFrame(() => {
      if (target?.isConnected && !target.disabled) target.focus()
    })
  }

  function openEditor(nextEditor, opener) {
    editorOpener.current = opener
    setEditor(nextEditor)
  }

  function closeEditor() {
    setEditor(null)
    restoreEditorFocus()
  }

  function saved(kind, mode, result) {
    setEditor(null)
    setNotice(`${kind === 'material' ? 'material' : 'category'}:${mode === 'create' ? 'create' : 'edit'}`)
    if (kind === 'category') {
      setCategoryRevision(value => value + 1)
      setCategoryOptionsRevision(value => value + 1)
      setMaterialRevision(value => value + 1)
    } else {
      setMaterialRevision(value => value + 1)
    }
    setDetail({ kind, status: 'ready', resource: result.resource, etag: result.etag })
    restoreEditorFocus()
  }

  function switchSection(next) {
    setSection(next)
    closeDetail()
    setEditor(null)
    setNotice(null)
  }

  function tabKeys(event) {
    const current = catalogSections.findIndex(([key]) => key === section)
    const next = nextTabIndex(event.key, current, catalogSections.length, getComputedStyle(event.currentTarget).direction === 'rtl')
    if (next === null) return
    event.preventDefault()
    const [key] = catalogSections[next]
    if (key !== section) switchSection(key)
    document.getElementById(`catalog-tab-${key}`)?.focus()
  }

  const retryCategoryOptions = () => setCategoryOptionsRevision(value => value + 1)
  const headingActions = canManage && <><button className="catalog-button catalog-button--quiet" type="button" onClick={event => openEditor({ kind: 'category', mode: 'create' }, event.currentTarget)}>{t("Create category")}</button><button className="catalog-button" type="button" onClick={event => openEditor({ kind: 'material', mode: 'create' }, event.currentTarget)}>{t("Create material")}</button></>
  return (
    <section className="catalog-page" aria-labelledby="catalog-title">
      <header className="catalog-heading"><div><span className="eyebrow">{t("Shared reference data")}</span><h1 id="catalog-title">{t("Material catalog")}</h1><p>{t("Browse the global catalog used by BuildPro procurement workflows.")}</p></div><div className="catalog-heading__actions"><span className="catalog-readonly">{canManage ? t('Procurement management') : t('Read-only view')}</span>{headingActions}</div></header>
      {notice && <p className="catalog-notice" role="status">{savedNotices[notice]()}</p>}
      <CategoryOptionsFeedback state={categoryOptions} onRetry={retryCategoryOptions} />
      {editor && <CatalogEditor api={api} categoryOptions={categoryOptions} editor={editor} onCancel={closeEditor} onRetryCategoryOptions={retryCategoryOptions} onSaved={saved} onSessionExpired={onSessionExpired} />}
      <div className="catalog-tabs" role="tablist" aria-label={t("Catalog sections")} onKeyDown={tabKeys}>
        {catalogSections.map(([key, label]) => <button key={key} id={`catalog-tab-${key}`} type="button" role="tab" aria-selected={section === key} aria-controls={`catalog-panel-${key}`} tabIndex={section === key ? 0 : -1} onClick={() => switchSection(key)}>{t(label)}</button>)}
      </div>
      {catalogSections.map(([key]) => <div key={key} role="tabpanel" id={`catalog-panel-${key}`} aria-labelledby={`catalog-tab-${key}`} hidden={section !== key}>
        {section === key && (key === 'materials'
          ? <MaterialsView state={materials} query={materialsQuery} setQuery={setMaterialsQuery} search={materialSearch} setSearch={setMaterialSearch} optionsState={categoryOptions} retry={() => setMaterialRevision(value => value + 1)} openDetail={openDetail} />
          : <CategoriesView state={categories} query={categoriesQuery} setQuery={setCategoriesQuery} search={categorySearch} setSearch={setCategorySearch} retry={() => setCategoryRevision(value => value + 1)} openDetail={openDetail} showMaterials={item => { setMaterialsQuery(previous => ({ ...previous, materialCategoryId: item.materialCategoryId, page: 1 })); switchSection('materials') }} />)}
      </div>)}
      <Detail canManage={canManage} detail={detail} onClose={closeDetail} onImageChanged={id => openDetail('material', id)} onEdit={(value, opener) => openEditor({ kind: value.kind, mode: 'edit', resource: value.resource, etag: value.etag }, opener)} />
    </section>
  )
}

const catalogSections = [['materials', 'Materials'], ['categories', 'Categories']]

function MaterialsView({ state, query, setQuery, search, setSearch, optionsState, retry, openDetail }) {
  const optionsReady = optionsState.status === 'ready'
  return <><form className="catalog-toolbar" role="search" onSubmit={event => { event.preventDefault(); setQuery(previous => ({ ...previous, search, page: 1 })) }}><label className="catalog-search">{t("Search materials")}<input type="search" value={search} onChange={event => setSearch(event.target.value)} /></label><label>{t("Category")}<select value={optionsReady ? query.materialCategoryId ?? '' : ''} disabled={!optionsReady || optionsState.data.length === 0} onChange={event => setQuery(previous => ({ ...previous, materialCategoryId: event.target.value || null, page: 1 }))}><option value="">{optionsReady ? t('All categories') : t('Categories unavailable')}</option>{optionsState.data.map(item => <option key={item.materialCategoryId} value={item.materialCategoryId}>{item.name}</option>)}</select></label><label>{t("Sort by")}<select value={query.sort} onChange={event => setQuery(previous => ({ ...previous, sort: event.target.value, page: 1 }))}><option value="name">{t("Material name")}</option><option value="categoryName">{t("Category name")}</option></select></label><label>{t("Direction")}<select value={query.direction} onChange={event => setQuery(previous => ({ ...previous, direction: event.target.value, page: 1 }))}><option value="asc">{t("Ascending")}</option><option value="desc">{t("Descending")}</option></select></label><button className="catalog-button">{t("Search")}</button></form><Feedback state={state} onRetry={retry} emptyTitle={t("No materials found")} emptyMessage={t("No materials match the current filters.")} />{state.value?.data.length > 0 && <><div className="catalog-table-wrap" tabIndex={0} role="region" aria-label={t("Shared materials table")}><table className="bp-table bp-table--stack"><caption className="sr-only">{t("Shared materials")}</caption><thead><tr><th>{t("Material")}</th><th>{t("Category")}</th><th>{t("Default unit")}</th><th><span className="sr-only">{t("Actions")}</span></th></tr></thead><tbody>{state.value.data.map(item => <tr key={item.materialId}><th scope="row"><span className="bp-table__lead"><span className="bp-thumb" aria-hidden="true"><Icon name="package" size={18} /></span>{item.name}</span></th><td data-label={t("Category")}>{item.materialCategoryName}</td><td data-label={t("Default unit")}>{item.defaultUnit}</td><td className="bp-table__action"><button className="catalog-link" type="button" onClick={() => void openDetail('material', item.materialId)}>{t("View details")}</button></td></tr>)}</tbody></table></div><Pagination page={state.value.page} onPage={page => setQuery(previous => ({ ...previous, page }))} /></>}</>
}

function CategoriesView({ state, query, setQuery, search, setSearch, retry, openDetail, showMaterials }) {
  return <><form className="catalog-toolbar catalog-toolbar--categories" role="search" onSubmit={event => { event.preventDefault(); setQuery(previous => ({ ...previous, search, page: 1 })) }}><label className="catalog-search">{t("Search categories")}<input type="search" value={search} onChange={event => setSearch(event.target.value)} /></label><label>{t("Direction")}<select value={query.direction} onChange={event => setQuery(previous => ({ ...previous, direction: event.target.value, page: 1 }))}><option value="asc">{t("Ascending")}</option><option value="desc">{t("Descending")}</option></select></label><button className="catalog-button">{t("Search")}</button></form><Feedback state={state} onRetry={retry} emptyTitle={t("No categories found")} emptyMessage={t("No categories match the current search.")} />{state.value?.data.length > 0 && <><div className="catalog-table-wrap" tabIndex={0} role="region" aria-label={t("Material categories table")}><table className="bp-table bp-table--stack"><caption className="sr-only">{t("Material categories")}</caption><thead><tr><th>{t("Category")}</th><th><span className="sr-only">{t("Actions")}</span></th></tr></thead><tbody>{state.value.data.map(item => <tr key={item.materialCategoryId}><th scope="row"><span className="bp-table__lead"><span className="bp-thumb bp-thumb--accent" aria-hidden="true"><Icon name="layers" size={18} /></span>{item.name}</span></th><td className="catalog-actions bp-table__action"><button className="catalog-link" type="button" onClick={() => void openDetail('category', item.materialCategoryId)}>{t("View details")}</button><button className="catalog-link" type="button" onClick={() => showMaterials(item)}>{t("View materials")}</button></td></tr>)}</tbody></table></div><Pagination page={state.value.page} onPage={page => setQuery(previous => ({ ...previous, page }))} /></>}</>
}
