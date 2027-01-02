import { useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { createProjectApi } from '../project-management/projectApi.js'
import { projectIdPattern } from '../project-management/projectValidation.js'
import { createTaskApi } from '../task-management/taskApi.js'
import { createMaterialRequestApi, createMaterialRequestApprovalApi } from '../material-requests/materialRequestApi.js'
import { createRfqApi } from '../rfq-management/rfqApi.js'
import { createQuotationApi } from '../supplier-quotations/quotationApi.js'
import { createPurchaseOrderApi } from '../purchase-orders/purchaseOrderApi.js'
import { createDeliveryApi } from '../delivery-receiving/deliveryApi.js'
import { t } from '../../i18n/i18n.js'
import { TeamDirectoryPage } from './TeamDirectoryPage.jsx'
import { TaskKanbanPage } from './TaskKanbanPage.jsx'
import { DemandGalleryPage } from './DemandGalleryPage.jsx'
import { DecisionStudioPage } from './DecisionStudioPage.jsx'
import { CommercialIntelligencePage } from './CommercialIntelligencePage.jsx'
import { PurchaseOrderStudio } from './PurchaseOrderStudio.jsx'
import { LogisticsCenter } from './LogisticsCenter.jsx'
import { QuotationComparison, QuotationDetails, SubmittedQuotations } from './ManagerQuotations.jsx'
import './manager-workspace.css'

// Route adapters for the Manager experience. Each builds the existing feature API clients from the authenticated
// request; the server still authorizes every call, and these screens add no write the Manager role lacks.

function useApis(request) {
  return useMemo(() => ({
    projects: createProjectApi(request),
    tasks: createTaskApi(request),
    requests: { ...createMaterialRequestApi(request), ...createMaterialRequestApprovalApi(request) },
    rfqs: createRfqApi(request),
    quotations: createQuotationApi(request),
    orders: createPurchaseOrderApi(request),
    deliveries: createDeliveryApi(request),
  }), [request])
}

function Invalid({ title }) {
  return <section className="aw-page"><h1 tabIndex={-1}>{t(title)}</h1><a className="aw-text-link" href="/projects" onClick={followLink}>{t('Back to Projects')}</a></section>
}

/** Manager areas inside one Project: team, tasks, material requests, approvals and RFQs. */
export function ManagerProjectArea({ auth, projectId, area, requestId }) {
  const apis = useApis(auth.request)
  const user = auth.current.user
  if (!projectIdPattern.test(projectId) || (requestId && !projectIdPattern.test(requestId))) return <Invalid title="Project unavailable" />
  const id = projectId.toLowerCase()
  if (area === 'team') return <TeamDirectoryPage key={id} api={apis.projects} projectId={id} currentUserId={user.id} />
  if (area === 'tasks') return <TaskKanbanPage key={id} api={apis.tasks} projects={apis.projects} catalog={apis.requests} projectId={id} />
  if (area === 'material-requests') return <DemandGalleryPage key={id} api={apis.requests} tasks={apis.tasks} projects={apis.projects} projectId={id} />
  if (area === 'approvals') return <DecisionStudioPage key={id} api={apis.requests} tasks={apis.tasks} projects={apis.projects} projectId={id} requestId={requestId?.toLowerCase()} user={user} />
  return <CommercialIntelligencePage key={id} rfqs={apis.rfqs} quotations={apis.quotations} orders={apis.orders} projects={apis.projects} projectId={id} />
}

export function ManagerOrdersRoute({ auth, orderId }) {
  const apis = useApis(auth.request)
  return <PurchaseOrderStudio orders={apis.orders} deliveries={apis.deliveries} orderId={orderId?.toLowerCase()} />
}

export function ManagerDeliveriesRoute({ auth, deliveryId }) {
  const apis = useApis(auth.request)
  return <LogisticsCenter deliveries={apis.deliveries} deliveryId={deliveryId?.toLowerCase()} />
}

export function ManagerQuotationRoute({ auth, rfqId, quotationId, comparison = false }) {
  const apis = useApis(auth.request)
  if (quotationId) return <QuotationDetails key={quotationId} quotations={apis.quotations} rfqs={apis.rfqs} quotationId={quotationId.toLowerCase()} />
  if (comparison) return <QuotationComparison key={rfqId} orders={apis.orders} rfqs={apis.rfqs} rfqId={rfqId.toLowerCase()} />
  return <SubmittedQuotations key={rfqId} quotations={apis.quotations} orders={apis.orders} rfqs={apis.rfqs} rfqId={rfqId.toLowerCase()} />
}
