import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useMemo, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { createCatalogApi } from '../material-management/catalogApi.js'
import { createSupplierApi } from './supplierApi.js'
import { availabilityLabel, supplierAffordances, supplierId, supplierManage, supplierRoot } from './supplierValidation.js'
import { SupplierOwner } from './SupplierOwner.jsx'
import { SupplierFilters, SupplierPagination, SupplierReadState } from './SupplierControls.jsx'
import { useSupplierRead } from './useSupplierRequests.js'
import './supplierCatalog.css'
import { t } from '../../i18n/i18n.js'
import { EmptyState } from '../../components/EmptyState.jsx'

export function SupplierWorkspace({ auth, path }) {
  const api = useMemo(() => createSupplierApi(auth.request), [auth.request])
  const catalog = useMemo(() => createCatalogApi(), [])
  const access = supplierAffordances(auth.current.user)
  if (path === supplierManage) {
    return access.manage ? <SupplierOwner api={api} catalog={catalog} onSessionExpired={auth.retry} /> : <SupplierUnavailable />
  }
  if (!access.discover) return <SupplierUnavailable />
  if (path === supplierRoot) return <SupplierDirectory api={api} catalog={catalog} />
  let id
  try { id = supplierId(path.slice(supplierRoot.length + 1), 'supplierId') } catch { return <SupplierUnavailable /> }
  return <SupplierDetail key={id} api={api} catalog={catalog} id={id} />
}

function SupplierDirectory({ api, catalog }) {
  const [query, setQuery] = useState({})
  const load = useCallback(signal => api.directory(query, signal), [api, query])
  const request = useSupplierRead(load)
  return <section className="projects-page supplier-page">
    <header className="project-page-header"><div><h1>{t("Find Suppliers")}</h1><p>{t("Browse active suppliers and their material listings.")}</p></div></header>
    <article className="project-panel supplier-panel">
      <h2>{t("Supplier directory")}</h2>
      <SupplierFilters catalog={catalog} label={t("Search supplier names")} onApply={setQuery} />
      <SupplierReadState request={request} loading={t("Loading suppliers…")} />
      {request.data && <>
        {request.data.data.length ? <ul className="supplier-results">
          {request.data.data.map(supplier => <li key={supplier.supplierId}>
            <h3><a className="project-text-link" href={`${supplierRoot}/${supplier.supplierId}`} onClick={followLink}>
              {supplier.companyName}</a></h3>
          </li>)}
        </ul> : <EmptyState role="status" variant="search" title={t("No suppliers match these filters.")} />}
        <SupplierPagination page={request.data.page} onPage={page => setQuery({ ...query, page })} />
      </>}
    </article>
  </section>
}

function SupplierDetail({ api, catalog, id }) {
  const load = useCallback(signal => api.buyerProfile(id, signal), [api, id])
  const request = useSupplierRead(load)
  return <section className="projects-page supplier-page">
    <a className="project-text-link" href={supplierRoot} onClick={followLink}>{t("Back to suppliers")}</a>
    <header className="project-page-header"><div><h1>{request.data?.companyName ?? t('Supplier details')}</h1></div></header>
    <SupplierReadState request={request} loading={t("Loading supplier details…")} />
    {request.data && <BuyerListings api={api} catalog={catalog} id={id} />}
  </section>
}

function BuyerListings({ api, catalog, id }) {
  const [query, setQuery] = useState({})
  const load = useCallback(signal => api.buyerListings(id, query, signal), [api, id, query])
  const request = useSupplierRead(load)
  return <article className="project-panel supplier-panel">
    <h2>{t("Supplier materials")}</h2>
    <SupplierFilters catalog={catalog} label={t("Search material names")} onApply={setQuery} />
    <SupplierReadState request={request} loading={t("Loading supplier materials…")} />
    {request.data && <>
      {request.data.data.length ? <ul className="supplier-results">
        {request.data.data.map(material => <li key={material.materialId}>
          <div><RecordImage kind="supplier-products" supplierId={id} id={material.materialId}
            className="bp-record-mark" alt={t('Product image')} /><h3>{material.name}</h3><p>{material.materialCategoryName} · {material.defaultUnit}</p></div>
          <p>{t(availabilityLabel(material.availabilityStatus))}</p>
        </li>)}
      </ul> : <EmptyState role="status" variant="search" compact title={t("No supplier materials match these filters.")} />}
      <SupplierPagination page={request.data.page} onPage={page => setQuery({ ...query, page })} />
    </>}
  </article>
}

function SupplierUnavailable() {
  return <section className="project-panel"><h1>{t("Supplier Catalog unavailable")}</h1><p>{t("Your account cannot open this workspace.")}</p>
    <a href="/" className="project-text-link" onClick={followLink}>{t("Back to account")}</a></section>
}
