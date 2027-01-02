import { useCallback, useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { createCatalogApi } from '../material-management/catalogApi.js'
import { projectIdPattern } from '../project-management/projectValidation.js'
import { createRfqApi } from '../rfq-management/rfqApi.js'
import { createQuotationApi } from '../supplier-quotations/quotationApi.js'
import { createPurchaseOrderApi } from '../purchase-orders/purchaseOrderApi.js'
import { createDeliveryApi } from '../delivery-receiving/deliveryApi.js'
import { createSupplierApi } from '../supplier-catalog/supplierApi.js'
import { t } from '../../i18n/i18n.js'
import { SupplierDashboard } from './SupplierDashboard.jsx'
import { SupplierProfileStudio } from './SupplierProfileStudio.jsx'
import { SupplierListings } from './SupplierListings.jsx'
import { InvitationDetail, InvitationDirectory } from './Invitations.jsx'
import { QuotationBuilder } from './QuotationBuilder.jsx'
import { FulfillmentBuilder } from './FulfillmentBuilder.jsx'
import { ShipmentExecution } from './ShipmentExecution.jsx'

// Route adapter for Supplier-only sessions. It builds the existing supplier-facing API clients; the server scopes every
// call to the supplier organization, and these screens expose no buyer data or operation the API does not offer.
const valid = (...ids) => ids.every(id => id === undefined || projectIdPattern.test(id))

/** `route.screen`: dashboard, profile, listings, invitations, invitation, quotation, fulfillment or shipments. */
export function SupplierExperience({ auth, route }) {
  const { request, retry } = auth
  const apis = useMemo(() => ({
    suppliers: createSupplierApi(request), catalog: createCatalogApi(), rfqs: createRfqApi(request), quotations: createQuotationApi(request),
    orders: createPurchaseOrderApi(request), deliveries: createDeliveryApi(request),
  }), [request])
  const onError = useCallback(error => { if (error?.status === 401) retry() }, [retry])
  if (!valid(route.rfqId, route.orderId, route.deliveryId)) return <Unavailable />
  const id = value => value?.toLowerCase()
  switch (route.screen) {
    case 'dashboard': return <SupplierDashboard auth={auth} apis={apis} />
    case 'profile': return <SupplierProfileStudio apis={apis} onSessionExpired={retry} />
    case 'listings': return <SupplierListings apis={apis} onSessionExpired={retry} />
    case 'invitations': return <InvitationDirectory apis={apis} onError={onError} />
    case 'invitation': return <InvitationDetail key={route.rfqId} apis={apis} rfqId={id(route.rfqId)} onError={onError} />
    case 'quotation': return <QuotationBuilder key={route.rfqId} apis={apis} rfqId={id(route.rfqId)} onError={onError} />
    case 'fulfillment': return <FulfillmentBuilder key={route.orderId} apis={apis} orderId={id(route.orderId)} onError={onError} />
    case 'shipments': return <ShipmentExecution apis={apis} deliveryId={id(route.deliveryId)} onError={onError} />
    default: return <Unavailable />
  }
}

function Unavailable() {
  return <section className="aw-page"><h1 tabIndex={-1}>{t('Page unavailable')}</h1><a className="aw-text-link" href="/dashboard" onClick={followLink}>{t('Back to dashboard')}</a></section>
}
