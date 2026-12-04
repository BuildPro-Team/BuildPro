import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute } from '../app/navigation.js'
import { supplierManage, supplierRoot } from '../features/supplier-catalog/supplierValidation.js'
import { dashboardRoles } from '../features/dashboard/dashboardApi.js'
import { canReadProjects } from '../features/project-management/projectValidation.js'
import { canReadMessages } from '../features/messaging/messagingApi.js'
import { canViewBuyerDeliveries } from '../features/delivery-receiving/deliveryApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../features/rfq-management/rfqApi.js'

const compactNavigation = '(max-width: 820px)'

export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, onNavigate }) {
  const [drawerPath, setDrawerPath] = useState(null)
  const ordersPath = canViewSupplierRfqs(user) ? '/supplier/purchase-orders' : canViewBuyerRfqs(user) ? '/purchase-orders' : null
  const deliveryPath = canViewSupplierRfqs(user) ? '/supplier/deliveries' : canViewBuyerDeliveries(user) ? '/deliveries' : null
  const messagesArea = Boolean(messagingRoute(path))
  const deliveryArea = Boolean(deliveryRoute(path))
  const ordersArea = !deliveryArea && ordersPath && (path === ordersPath || path.startsWith(ordersPath + '/'))
  const projectArea = path.startsWith('/projects') || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)

  const [compact, setCompact] = useState(() => window.matchMedia(compactNavigation).matches)
  const sidebar = useRef(null)
  const menu = useRef(null)
  const closeMenu = useRef(null)
  const main = useRef(null)
  const previousPath = useRef(path)
  const wasDrawerOpen = useRef(false)
  const moveFocusOnResize = useRef(false)
  const drawerOpen = compact && drawerPath === path
  const closeDrawer = () => setDrawerPath(null)

  useEffect(() => {
    const media = window.matchMedia(compactNavigation)
    const changed = ({ matches }) => {
      const panel = sidebar.current
      if (!panel) return
      const focused = document.activeElement
      moveFocusOnResize.current = matches ? panel.contains(focused) : focused === menu.current
      setCompact(matches)
      if (!matches) setDrawerPath(null)
    }
    media.addEventListener('change', changed)
    return () => media.removeEventListener('change', changed)
  }, [])

  useLayoutEffect(() => {
    const restoreFocus = wasDrawerOpen.current || moveFocusOnResize.current
    wasDrawerOpen.current = drawerOpen
    moveFocusOnResize.current = false
    if (drawerOpen) {
      closeMenu.current.focus()
    } else if (restoreFocus && previousPath.current === path) {
      if (compact) {
        menu.current.focus()
      } else if (!sidebar.current.contains(document.activeElement)) {
        const destination = sidebar.current.querySelector('[aria-current="page"]')
          ?? sidebar.current.querySelector('.nav-link')
        destination?.focus()
      }
    }
  }, [compact, drawerOpen, path])

  useLayoutEffect(() => {
    if (previousPath.current === path) return
    previousPath.current = path
    setDrawerPath(null)
    const content = main.current
    const focusHeading = () => {
      const heading = content.querySelector('h1')
      if (!heading) return false
      if (!heading.hasAttribute('tabindex')) heading.tabIndex = -1
      heading.focus()
      return true
    }
    if (focusHeading()) return

    // Some details display a loading state before the heading is available.
    content.focus()
    const observer = new MutationObserver(() => {
      if (document.activeElement !== content || focusHeading()) observer.disconnect()
    })
    observer.observe(content, { childList: true, subtree: true })
    return () => observer.disconnect()
  }, [path])

  function followNavigationLink(event) {
    followLink(event)
    if (event.defaultPrevented) closeDrawer()
  }

  function navigationKeys(event) {
    if (!drawerOpen) return
    if (event.key === 'Escape') { event.preventDefault(); closeDrawer() }
    if (event.key === 'Tab') {
      const links = [...sidebar.current.querySelectorAll('button:not([disabled]), a[href]')]
      const first = links[0]; const last = links.at(-1)
      if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus() }
      else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus() }
    }
  }
  return (
    <div className="app-shell">
      <div id="primary-sidebar" ref={sidebar} inert={compact && !drawerOpen} onKeyDown={navigationKeys}
        className={`sidebar${drawerOpen ? ' sidebar--open' : ''}`}
        role={drawerOpen ? 'dialog' : 'complementary'} aria-modal={drawerOpen || undefined}
        aria-label={drawerOpen ? 'Workspace navigation' : undefined}>
        <div className="brand">
          <span className="brand__mark" aria-hidden="true">BP</span>
          <span>
            <strong>BuildPro</strong>
            <small>Procurement workspace</small>
          </span>
          {drawerOpen && <button type="button" ref={closeMenu} className="sidebar-close" aria-label="Close navigation"
            onClick={closeDrawer}><span aria-hidden="true">×</span></button>}
        </div>

        <nav aria-label="Primary navigation">
          <p className="nav-label">Workspace</p>
          <ul className="nav-list">
            <li><button type="button" className={`nav-link${path === '/' ? ' nav-link--active' : ''}`} aria-current={path === '/' ? 'page' : undefined} onClick={() => { onNavigate('account'); closeDrawer() }}><span className="nav-link__dot" aria-hidden="true" />Account</button></li>
            {dashboardRoles(user).length > 0 && <li><a className={`nav-link${path === '/dashboard' ? ' nav-link--active' : ''}`} aria-current={path === '/dashboard' ? 'page' : undefined} href="/dashboard" onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Dashboard</a></li>}
            {/* Material Requests are Project-scoped (contract §7), so they are reached through Projects. */}
            {canReadProjects(user) && <li><a className={`nav-link${projectArea ? ' nav-link--active' : ''}`} aria-current={projectArea ? 'page' : undefined} href="/projects" onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Projects</a></li>}
            {canBrowseCatalog && <li><button type="button" className={`nav-link${path === '/catalog' ? ' nav-link--active' : ''}`} aria-current={path === '/catalog' ? 'page' : undefined} onClick={() => { onNavigate('catalog'); closeDrawer() }}><span className="nav-link__dot" aria-hidden="true" />Material Catalog</button></li>}
            {supplierAccess?.manage && <li><a className={`nav-link${path === supplierManage ? ' nav-link--active' : ''}`} aria-current={path === supplierManage ? 'page' : undefined} href={supplierManage} onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Supplier Catalog</a></li>}
            {supplierAccess?.discover && <li><a className={`nav-link${supplierPath(path) && path !== supplierManage ? ' nav-link--active' : ''}`} aria-current={supplierPath(path) && path !== supplierManage ? 'page' : undefined} href={supplierRoot} onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Find Suppliers</a></li>}
            {supplierAccess?.manage && <li><a className={`nav-link${supplierRfqPath(path) ? ' nav-link--active' : ''}`} aria-current={supplierRfqPath(path) ? 'page' : undefined} href="/supplier/rfqs" onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />RFQ Invitations</a></li>}
            {ordersPath && <li><a className={`nav-link${ordersArea ? ' nav-link--active' : ''}`} aria-current={ordersArea ? 'page' : undefined} href={ordersPath} onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Purchase Orders</a></li>}
            {deliveryPath && <li><a className={`nav-link${deliveryArea ? ' nav-link--active' : ''}`} aria-current={deliveryArea ? 'page' : undefined} href={deliveryPath} onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Deliveries</a></li>}
            <li><a className={`nav-link${path === '/notifications' ? ' nav-link--active' : ''}`} aria-current={path === '/notifications' ? 'page' : undefined} href="/notifications" onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Notifications</a></li>
            {canReadMessages(user) && <li><a className={`nav-link${messagesArea ? ' nav-link--active' : ''}`} aria-current={messagesArea ? 'page' : undefined} href="/messages" onClick={followNavigationLink}><span className="nav-link__dot" aria-hidden="true" />Messages</a></li>}
          </ul>
        </nav>

        <div className="sidebar__note">
          <span className="eyebrow eyebrow--dark">Your workspace</span>
          <p>Access is based on your account and each resource.</p>
        </div>
      </div>

      <div className="shell-content" inert={drawerOpen}>
        <header className="topbar">
          {compact && <button
            type="button"
            className="menu-button"
            ref={menu}
            aria-controls="primary-sidebar"
            aria-label="Toggle navigation"
            aria-haspopup="dialog"
            aria-expanded={drawerOpen}
            onClick={() => setDrawerPath(path)}
          >
            <span />
            <span />
            <span />
          </button>}
          <div>
            <span className="topbar__context">Signed in</span>
            <strong>{path === '/catalog' ? 'Material catalog' : supplierPath(path) ? 'Supplier catalog' : 'Your workspace'}</strong>
          </div>
          <span className="topbar__user">{user.fullName}</span>
          <button className="auth-secondary" type="button" onClick={onLogout}>Sign out</button>
        </header>

        <main className="main-content" ref={main} tabIndex={-1}>{children}</main>
      </div>

      {drawerOpen && (
        <button
          className="sidebar-backdrop"
          type="button"
          aria-hidden="true"
          tabIndex={-1}
          onClick={closeDrawer}
        />
      )}
    </div>
  )
}
