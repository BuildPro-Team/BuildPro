import { RecordImageContext } from '../components/RecordImageContext.js'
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
import { followLink, navigate, usePath, supplierPath, supplierRfqPath, buyerRfqPath, quotationRoute, purchaseOrderRoute, deliveryRoute, messagingRoute } from './navigation.js'
import { t, useLanguage } from '../i18n/i18n.js'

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

  useEffect(() => {
    if (path === '/catalog' && !catalogAllowed) navigate('/', { replace: true })
  }, [path, catalogAllowed])

  const onNavigate = view => navigate(view === 'catalog' ? '/catalog' : '/')

  const imageRequest = import.meta.env.VITE_BUILDPRO_RECORD_IMAGES_PREVIEW === 'true' ? auth.request : null
  return <RecordImageContext.Provider value={imageRequest}>
    <AppLayout user={auth.current.user} onLogout={auth.logout} path={displayPath} canBrowseCatalog={catalogAllowed} supplierAccess={supplierAffordances(auth.current.user)} onNavigate={onNavigate}>
    {auth.error && <p role="status">{t("Your session could not be rechecked. Your account is kept; server access checks still apply.")}</p>}
    {displayPath === '/' ? <AccountPage current={auth.current} onCheck={auth.retry} />
      : displayPath === '/catalog' ? (catalogAllowed
          ? <MaterialCatalogPage key={canManageCatalog ? 'manage' : 'read'} canManage={canManageCatalog} onSessionExpired={auth.retry} />
          : <AccountPage current={auth.current} onCheck={auth.retry} />)
        : displayPath === '/dashboard' ? <DashboardPage auth={auth} />
        : displayPath === '/notifications' ? <NotificationInbox auth={auth} />
        : messaging ? <MessagingRoute auth={auth} {...messaging} />
        : delivery ? <DeliveryRoute auth={auth} {...delivery} />
        : orders ? <PurchaseOrderRoute auth={auth} {...orders} />
        : quote ? <QuotationRoute auth={auth} {...quote} />
        : supplierRfqPath(displayPath) ? <RfqRoute auth={auth} supplier rfqId={displayPath.split('/')[3]} />
        : buyerRfqPath(displayPath) ? <RfqRoute auth={auth} rfqId={displayPath.split('/')[2]} />
        : displayPath.startsWith('/tasks/') ? <TaskRoute auth={auth} taskId={displayPath.slice('/tasks/'.length)} />
        : displayPath.startsWith('/projects') ? <ProjectWorkspace auth={auth} path={displayPath} />
          : displayPath.startsWith('/material-requests/') ? <MaterialRequestRoute auth={auth} requestId={displayPath.slice('/material-requests/'.length)} />
          : supplierPath(displayPath) ? <SupplierWorkspace key={displayPath} auth={auth} path={displayPath} />
            : <section><h1>{t("Page unavailable")}</h1><a href="/" onClick={followLink}>{t("Back to account")}</a></section>}
    </AppLayout>
  </RecordImageContext.Provider>
}
