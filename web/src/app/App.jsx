import { TaskRoute } from '../features/task-management/TaskPages.jsx'
import { useEffect, useRef } from 'react'
import { AppLayout } from '../layouts/AppLayout.jsx'
import { AuthenticationGate } from '../features/authentication/AuthenticationGate.jsx'
import { AccountPage } from '../features/authentication/AccountPage.jsx'
import { DashboardPage } from '../features/dashboard/DashboardPage.jsx'
import { ProjectWorkspace } from '../features/project-management/ProjectWorkspace.jsx'
import { MaterialRequestRoute } from '../features/material-requests/MaterialRequestPages.jsx'
import { MaterialCatalogPage } from '../features/material-management/MaterialCatalogPage.jsx'
import { canBrowseCatalog } from '../features/material-management/catalogViewModel.js'
import { NotificationInbox } from '../features/notifications/NotificationInbox.jsx'
import { MessagingRoute } from '../features/messaging/MessagingPages.jsx'
import { DeliveryRoute } from '../features/delivery-receiving/DeliveryPages.jsx'
import { PurchaseOrderRoute } from '../features/purchase-orders/PurchaseOrderPages.jsx'
import { QuotationRoute } from '../features/supplier-quotations/QuotationPages.jsx'
import { RfqRoute } from '../features/rfq-management/RfqPages.jsx'
import { SupplierWorkspace } from '../features/supplier-catalog/SupplierWorkspace.jsx'
import { supplierAffordances } from '../features/supplier-catalog/supplierValidation.js'
import { adminRoute, followLink, navigate, usePath, supplierPath, supplierRfqPath, buyerRfqPath, quotationRoute, purchaseOrderRoute, deliveryRoute, messagingRoute, requestBuilderRoute } from './navigation.js'
import { t, useLanguage } from '../i18n/i18n.js'
import { forgetProjectContext } from './projectContext.js'
import { isEngineerExperience } from '../features/site-engineer-workspace/siteModel.js'
import { SiteDashboard } from '../features/site-engineer-workspace/SiteDashboard.jsx'
import { SiteDeliveriesRoute, SiteRequestRoute, SiteTaskRoute } from '../features/site-engineer-workspace/SiteRoutes.jsx'
import { isManagerOversight } from '../features/manager-workspace/managerPresentation.js'
import { ManagerAccountPage } from '../features/manager-workspace/ManagerAccountPage.jsx'
import { CatalogAtelier } from '../features/manager-workspace/CatalogAtelier.jsx'
import { NotificationsCenter } from '../features/manager-workspace/NotificationsCenter.jsx'
import { ManagerMessagingRoute } from '../features/manager-workspace/ManagerMessaging.jsx'
import { ManagerDeliveriesRoute, ManagerOrdersRoute, ManagerQuotationRoute } from '../features/manager-workspace/ManagerRoutes.jsx'
import { isPlatformAdministrator } from '../features/admin-workspace/adminApi.js'
import { AdminUnavailable, AdminWorkspace } from '../features/admin-workspace/AdminWorkspace.jsx'
import { isProcurementExperience, isSupplierExperience } from '../features/procurement-workspace/procurementModel.js'
import { procurementScreen, supplierScreen } from '../features/procurement-workspace/experienceRoutes.js'
import { ProcurementWorkspace } from '../features/procurement-workspace/ProcurementRoutes.jsx'
import { SupplierExperience } from '../features/supplier-workspace/SupplierRoutes.jsx'

export default function App() {
  // Subscribing here re-renders the whole tree on a language switch without remounting sessions or forms.
  useLanguage()
  return <AuthenticationGate>{auth => <AuthenticatedWorkspace auth={auth} />}</AuthenticationGate>
}

function AuthenticatedWorkspace({ auth }) {
  const path = usePath()
  const previousGeneration = useRef(auth.generation)
  const generationChanged = previousGeneration.current !== auth.generation

  useEffect(() => {
    previousGeneration.current = auth.generation
    if (generationChanged) forgetProjectContext()
    if (generationChanged && (location.pathname === '/catalog' || supplierPath(location.pathname))) navigate('/', { replace: true })
  }, [auth.generation, generationChanged])

  return <PrivateWorkspace key={auth.generation} auth={auth} path={path} resetCatalog={generationChanged} />
}

function PrivateWorkspace({ auth, path, resetCatalog }) {
  const displayPath = resetCatalog && (path === '/catalog' || supplierPath(path)) ? '/' : path
  const quote = quotationRoute(displayPath)
  const orders = purchaseOrderRoute(displayPath)
  const delivery = deliveryRoute(displayPath)
  const messaging = messagingRoute(displayPath)
  const roles = auth.current.user.roles
  const catalogAllowed = canBrowseCatalog(roles)
  const canManageCatalog = roles.includes('PROCUREMENT_OFFICER')
  // Manager-only sessions use the Manager Architectural & Signature screens; mixed-role sessions keep the shared ones.
  const oversight = isManagerOversight(auth.current.user)
  // Site-Engineer-only sessions use the Site Engineer architectural screens; other roles keep their existing routes.
  const engineer = isEngineerExperience(auth.current.user)
  const builder = requestBuilderRoute(displayPath)
  // Organization-less System Administrator sessions use the Admin workspace. This only selects screens: every Admin
  // read is authorized by the server, and business routes stay closed to administrators in the interface as well.
  const platformAdmin = isPlatformAdministrator(auth.current.user)
  const admin = adminRoute(displayPath)
  // Procurement-Officer-only and Supplier-only sessions use their architectural screens for the paths those screens
  // cover; every other path, and every mixed-role session, keeps the existing shared screens.
  const procurement = isProcurementExperience(auth.current.user) ? procurementScreen(displayPath) : null
  const supplierExperience = isSupplierExperience(auth.current.user)
  const supplierView = supplierExperience ? supplierScreen(displayPath) : null

  useEffect(() => {
    if (path === '/catalog' && !catalogAllowed) navigate('/', { replace: true })
  }, [path, catalogAllowed])
  useEffect(() => {
    if (platformAdmin && path === '/') navigate('/admin', { replace: true })
  }, [path, platformAdmin])

  const onNavigate = view => navigate(view === 'catalog' ? '/catalog' : '/')

  if (platformAdmin) return <AppLayout user={auth.current.user} onLogout={auth.logout} path={displayPath} admin onNavigate={onNavigate} request={auth.request}>
    {auth.error && <p role="status">{t("Your session could not be rechecked. Your account is kept; server access checks still apply.")}</p>}
    {admin ? <AdminWorkspace key={displayPath} auth={auth} route={admin} />
      : displayPath === '/account' ? <AccountPage current={auth.current} onCheck={auth.retry} />
      : displayPath === '/' ? null
      : displayPath === '/notifications' ? <NotificationInbox auth={auth} />
      : <AdminUnavailable />}
  </AppLayout>

  return <AppLayout user={auth.current.user} onLogout={auth.logout} path={displayPath} canBrowseCatalog={catalogAllowed} supplierAccess={supplierAffordances(auth.current.user)} supplierExperience={supplierExperience} onNavigate={onNavigate} request={auth.request}>
    {auth.error && <p role="status">{t("Your session could not be rechecked. Your account is kept; server access checks still apply.")}</p>}
    {procurement ? <ProcurementWorkspace key={displayPath} auth={auth} route={procurement} />
      : supplierView ? <SupplierExperience key={displayPath} auth={auth} route={supplierView} />
      : (displayPath === '/' || displayPath === '/account') ? (oversight ? <ManagerAccountPage auth={auth} /> : <AccountPage current={auth.current} onCheck={auth.retry} />)
      : displayPath === '/catalog' ? (catalogAllowed
          ? (oversight && !canManageCatalog ? <CatalogAtelier onSessionExpired={auth.retry} /> : <MaterialCatalogPage key={canManageCatalog ? 'manage' : 'read'} canManage={canManageCatalog} onSessionExpired={auth.retry} />)
          : <AccountPage current={auth.current} onCheck={auth.retry} />)
        : displayPath === '/dashboard' ? (engineer ? <SiteDashboard auth={auth} /> : <DashboardPage auth={auth} />)
        : builder ? (engineer ? <SiteRequestRoute auth={auth} builder {...builder} /> : <section><h1>{t("Page unavailable")}</h1><a href="/projects" onClick={followLink}>{t("Back to Projects")}</a></section>)
        : displayPath === '/notifications' ? (oversight ? <NotificationsCenter auth={auth} /> : <NotificationInbox auth={auth} />)
        : messaging ? (oversight ? <ManagerMessagingRoute auth={auth} {...messaging} /> : <MessagingRoute auth={auth} {...messaging} />)
        : delivery ? (oversight && !delivery.supplier && !delivery.orderId ? <ManagerDeliveriesRoute auth={auth} deliveryId={delivery.deliveryId} />
          : engineer && !delivery.supplier && !delivery.orderId ? <SiteDeliveriesRoute auth={auth} deliveryId={delivery.deliveryId} /> : <DeliveryRoute auth={auth} {...delivery} />)
        : orders ? (oversight && !orders.supplier ? (orders.rfqId ? <ManagerQuotationRoute auth={auth} rfqId={orders.rfqId} comparison /> : <ManagerOrdersRoute auth={auth} orderId={orders.orderId} />) : <PurchaseOrderRoute auth={auth} {...orders} />)
        : quote ? (oversight && !quote.supplier ? <ManagerQuotationRoute auth={auth} rfqId={quote.rfqId} quotationId={quote.quotationId} /> : <QuotationRoute auth={auth} {...quote} />)
        : supplierRfqPath(displayPath) ? <RfqRoute auth={auth} supplier rfqId={displayPath.split('/')[3]} />
        : buyerRfqPath(displayPath) ? <RfqRoute auth={auth} rfqId={displayPath.split('/')[2]} />
        : displayPath.startsWith('/tasks/') ? (engineer ? <SiteTaskRoute auth={auth} taskId={displayPath.slice('/tasks/'.length)} /> : <TaskRoute auth={auth} taskId={displayPath.slice('/tasks/'.length)} />)
        : displayPath.startsWith('/projects') ? <ProjectWorkspace auth={auth} path={displayPath} />
          : displayPath.startsWith('/material-requests/') ? (engineer ? <SiteRequestRoute auth={auth} requestId={displayPath.slice('/material-requests/'.length)} /> : <MaterialRequestRoute auth={auth} requestId={displayPath.slice('/material-requests/'.length)} />)
          : supplierPath(displayPath) ? <SupplierWorkspace key={displayPath} auth={auth} path={displayPath} />
            : <section><h1>{t("Page unavailable")}</h1><a href="/" onClick={followLink}>{t("Back to account")}</a></section>}
  </AppLayout>
}
