import { useEffect, useRef, useState } from 'react'
import { followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute } from '../app/navigation.js'
import { supplierManage, supplierRoot } from '../features/supplier-catalog/supplierValidation.js'
import { dashboardRoles } from '../features/dashboard/dashboardApi.js'
import { canReadProjects } from '../features/project-management/projectValidation.js'

import { canReadMessages } from '../features/messaging/messagingApi.js'
import { canViewBuyerDeliveries } from '../features/delivery-receiving/deliveryApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../features/rfq-management/rfqApi.js'

export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, onNavigate }) {
  const [navigationOpen, setNavigationOpen] = useState(false)
  const ordersPath = canViewSupplierRfqs(user) ? '/supplier/purchase-orders' : canViewBuyerRfqs(user) ? '/purchase-orders' : null
  const deliveryPath = canViewSupplierRfqs(user) ? '/supplier/deliveries' : canViewBuyerDeliveries(user) ? '/deliveries' : null
  const messagesArea = Boolean(messagingRoute(path))
  const deliveryArea = Boolean(deliveryRoute(path))
  const ordersArea = ordersPath && (path === ordersPath || path.startsWith(ordersPath + '/'))
  const projectArea = path.startsWith('/projects') || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)

  const [compact, setCompact] = useState(() => window.matchMedia('(max-width: 820px)').matches)
  const sidebar = useRef(null)
  const menu = useRef(null)
  const closeMenu = useRef(null)
  const drawerOpen = compact && navigationOpen
  useEffect(() => {
    const media = window.matchMedia('(max-width: 820px)')
    const changed = () => {
      setCompact(media.matches)
      if (!media.matches) setNavigationOpen(false)
    }
    media.addEventListener('change', changed)
    return () => media.removeEventListener('change', changed)
  }, [])
  useEffect(() => {
    if (!drawerOpen) return
    const trigger = menu.current
    closeMenu.current?.focus()
    return () => trigger?.focus()
  }, [drawerOpen])
  function navigationKeys(event) {
    if (!drawerOpen) return
    if (event.key === 'Escape') { event.preventDefault(); setNavigationOpen(false) }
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
            onClick={() => setNavigationOpen(false)}><span aria-hidden="true">×</span></button>}
        </div>

        <nav aria-label="Primary navigation">
          <p className="nav-label">Workspace</p>
          <ul className="nav-list">
            <li><button type="button" className={`nav-link${path === '/' ? ' nav-link--active' : ''}`} aria-current={path === '/' ? 'page' : undefined} onClick={() => { onNavigate('account'); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Account</button></li>
            {dashboardRoles(user).length > 0 && <li><a className={`nav-link${path === '/dashboard' ? ' nav-link--active' : ''}`} aria-current={path === '/dashboard' ? 'page' : undefined} href="/dashboard" onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Dashboard</a></li>}
            {/* Material Requests are Project-scoped (contract §7), so they are reached through Projects. */}
            {canReadProjects(user) && <li><a className={`nav-link${projectArea ? ' nav-link--active' : ''}`} aria-current={projectArea ? 'page' : undefined} href="/projects" onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Projects</a></li>}
            <li><button type="button" className={`nav-link${path === '/catalog' ? ' nav-link--active' : ''}`} aria-current={path === '/catalog' ? 'page' : undefined} disabled={!canBrowseCatalog} onClick={() => { onNavigate('catalog'); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Material Catalog</button></li>
            {supplierAccess?.manage && <li><a className={`nav-link${path === supplierManage ? ' nav-link--active' : ''}`} aria-current={path === supplierManage ? 'page' : undefined} href={supplierManage} onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Supplier Catalog</a></li>}
            {supplierAccess?.discover && <li><a className={`nav-link${supplierPath(path) && path !== supplierManage ? ' nav-link--active' : ''}`} aria-current={supplierPath(path) && path !== supplierManage ? 'page' : undefined} href={supplierRoot} onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Find Suppliers</a></li>}
            {supplierAccess?.manage && <li><a className={`nav-link${supplierRfqPath(path) ? ' nav-link--active' : ''}`} aria-current={supplierRfqPath(path) ? 'page' : undefined} href="/supplier/rfqs" onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />RFQ Invitations</a></li>}
            {ordersPath && <li><a className={`nav-link${ordersArea ? ' nav-link--active' : ''}`} aria-current={ordersArea ? 'page' : undefined} href={ordersPath} onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Purchase Orders</a></li>}
            {deliveryPath && <li><a className={`nav-link${deliveryArea ? ' nav-link--active' : ''}`} aria-current={deliveryArea ? 'page' : undefined} href={deliveryPath} onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Deliveries</a></li>}
            <li><a className={`nav-link${path === '/notifications' ? ' nav-link--active' : ''}`} aria-current={path === '/notifications' ? 'page' : undefined} href="/notifications" onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Notifications</a></li>
            {canReadMessages(user) && <li><a className={`nav-link${messagesArea ? ' nav-link--active' : ''}`} aria-current={messagesArea ? 'page' : undefined} href="/messages" onClick={event => { followLink(event); setNavigationOpen(false) }}><span className="nav-link__dot" aria-hidden="true" />Messages</a></li>}
          </ul>
        </nav>

        <div className="sidebar__note">
          <span className="eyebrow eyebrow--dark">Your workspace</span>
          <p>Access is based on your account and each resource.</p>
        </div>
      </div>

      <div className="shell-content" inert={drawerOpen}>
        <header className="topbar">
          <button
            type="button"
            className="menu-button"
            ref={menu}
            aria-controls="primary-sidebar"
            aria-label="Toggle navigation"
            aria-expanded={drawerOpen}
            onClick={() => setNavigationOpen((isOpen) => !isOpen)}
          >
            <span />
            <span />
            <span />
          </button>
          <div>
            <span className="topbar__context">Signed in</span>
            <strong>{path === '/catalog' ? 'Material catalog' : supplierPath(path) ? 'Supplier catalog' : 'Your workspace'}</strong>
          </div>
          <span className="topbar__user">{user.fullName}</span>
          <button className="auth-secondary" type="button" onClick={onLogout}>Sign out</button>
        </header>

        <main className="main-content">{children}</main>
      </div>

      {drawerOpen && (
        <button
          className="sidebar-backdrop"
          type="button"
          aria-hidden="true"
          tabIndex={-1}
          onClick={() => setNavigationOpen(false)}
        />
      )}
    </div>
  )
}
