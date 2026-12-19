import { useCallback, useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { createCatalogApi } from '../material-management/catalogApi.js'
import { createProjectApi } from '../project-management/projectApi.js'
import { projectIdPattern } from '../project-management/projectValidation.js'
import { createRfqApi } from '../rfq-management/rfqApi.js'
import { createQuotationApi } from '../supplier-quotations/quotationApi.js'
import { createPurchaseOrderApi } from '../purchase-orders/purchaseOrderApi.js'
import { createSupplierApi } from '../supplier-catalog/supplierApi.js'
import { t } from '../../i18n/i18n.js'
import { ProcurementDashboard } from './ProcurementDashboard.jsx'
import { CatalogStudio } from './CatalogStudio.jsx'
import { SupplierDiscovery, SupplierProfile } from './SupplierDiscovery.jsx'
import { RfqWorkspace } from './RfqWorkspace.jsx'
import { RfqBuilder } from './RfqBuilder.jsx'
import { QuotationSelection } from './QuotationSelection.jsx'
import { OrderIssuance } from './OrderIssuance.jsx'

// Route adapter for Procurement-Officer-only sessions. It builds the existing feature API clients from the
// authenticated request; the server authorizes every call, and these screens add no operation the API lacks.
const valid = (...ids) => ids.every(id => id === undefined || id === null || projectIdPattern.test(id))

/**
 * `route.screen` is one of dashboard, catalog, suppliers, rfqs, builder, comparison or order; the other fields are
 * identifiers taken from the path. Invalid identifiers render an unavailable state without calling the API.
 */
export function ProcurementWorkspace({ auth, route }) {
  const { request, retry } = auth
  const apis = useMemo(() => ({
    projects: createProjectApi(request), rfqs: createRfqApi(request), quotations: createQuotationApi(request),
    orders: createPurchaseOrderApi(request), suppliers: createSupplierApi(request), catalog: createCatalogApi(),
  }), [request])
  const onError = useCallback(error => { if (error?.status === 401) retry() }, [retry])
  if (!valid(route.projectId, route.rfqId, route.quotationId, route.supplierId)) return <Unavailable />
  switch (route.screen) {
    case 'dashboard': return <ProcurementDashboard auth={auth} projects={apis.projects} />
    case 'catalog': return <CatalogStudio onSessionExpired={retry} />
    case 'suppliers': return route.supplierId
      ? <SupplierProfile key={route.supplierId} api={apis.suppliers} catalog={apis.catalog} projects={apis.projects} supplierId={route.supplierId.toLowerCase()} />
      : <SupplierDiscovery api={apis.suppliers} catalog={apis.catalog} />
    case 'rfqs': return <RfqWorkspace key={route.projectId ?? route.rfqId} apis={apis} projectId={route.projectId?.toLowerCase()} rfqId={route.rfqId?.toLowerCase()} onError={onError} />
    case 'builder': return <RfqBuilder key={route.projectId ?? route.rfqId} apis={apis} projectId={route.projectId} rfqId={route.rfqId} onError={onError} />
    case 'comparison': return <QuotationSelection key={route.rfqId} apis={apis} rfqId={route.rfqId.toLowerCase()} onError={onError} />
    case 'order': return <OrderIssuance key={`${route.rfqId}:${route.quotationId ?? ''}`} apis={apis} rfqId={route.rfqId} quotationId={route.quotationId} onError={onError} />
    default: return <Unavailable />
  }
}

function Unavailable() {
  return <section className="aw-page"><h1 tabIndex={-1}>{t('Page unavailable')}</h1><a className="aw-text-link" href="/dashboard" onClick={followLink}>{t('Back to dashboard')}</a></section>
}
