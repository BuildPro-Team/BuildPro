import { RecordImage } from '../components/RecordImage.jsx'
import { projectContext } from '../app/projectContext.js'
import { isManagerOversight, notificationsChanged } from '../features/manager-workspace/managerPresentation.js'
import { isEngineerExperience } from '../features/site-engineer-workspace/siteModel.js'
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { adminNavigation, adminRoute, projectArea as parseProjectArea, followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute, quotationRoute, buyerQuotationPath, supplierQuotationPath } from '../app/navigation.js'
import { BrandMark, Icon } from '../components/Icon.jsx'
import { ThemeSelector } from '../components/ThemeSelector.jsx'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher.jsx'
import { isSupplierExperience } from '../features/procurement-workspace/procurementModel.js'
import { supplierListingsPath } from '../features/procurement-workspace/experienceRoutes.js'
import { supplierManage, supplierRoot } from '../features/supplier-catalog/supplierValidation.js'
import { dashboardRoles } from '../features/dashboard/dashboardApi.js'
import { canReadProjects } from '../features/project-management/projectValidation.js'
import { canReadMessages } from '../features/messaging/messagingApi.js'
import { canViewBuyerDeliveries } from '../features/delivery-receiving/deliveryApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../features/rfq-management/rfqApi.js'
import { t } from '../i18n/i18n.js'
import { createNotificationApi } from '../features/notifications/notificationApi.js'
import { WorkspaceChromeContext } from './workspaceChromeContext.js'

const compactNavigation = '(max-width: 820px)'

export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, onNavigate, request, admin = false }) {
  const [drawerPath, setDrawerPath] = useState(null)
  const ordersPath = canViewSupplierRfqs(user) ? '/supplier/purchase-orders' : canViewBuyerRfqs(user) ? '/purchase-orders' : null
  const deliveryPath = canViewSupplierRfqs(user) ? '/supplier/deliveries' : canViewBuyerDeliveries(user) ? '/deliveries' : null
  const messagesArea = Boolean(messagingRoute(path))
  const deliveryArea = Boolean(deliveryRoute(path))
  const ordersArea = !deliveryArea && ordersPath && (path === ordersPath || path.startsWith(ordersPath + '/'))
  const projectArea = path.startsWith('/projects') || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || buyerQuotationPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)

  const [compact, setCompact] = useState(() => window.matchMedia(compactNavigation).matches)
  const [collapsed, setCollapsed] = useState(true)
  const [pageTitle, setPageTitle] = useState(null)
  const [actionTarget, setActionTarget] = useState(null)
  const chrome = useMemo(() => ({ path, setPageTitle, actionTarget }), [path, actionTarget])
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
  // Navigation keeps each destination's existing permission condition, element and handler.
  const link = (key, label, icon, href, active) => ({ key, label, icon, href, active })
  const action = (key, label, icon, onClick, active) => ({ key, label, icon, onClick, active })
  const manager = isManagerOversight(user)
  const unread = useUnreadCount(manager ? request : null, path)
  const engineer = isEngineerExperience(user)
  const contextProject = manager || engineer ? projectContext(path, user.id) : null
  const activeProjectArea = parseProjectArea(path)
  const projectLink = (area, label, icon) => link(
    'project-' + area, label, icon, '/projects/' + contextProject + '/' + area, activeProjectArea?.area === area,
  )
  const adminSection = adminRoute(path)?.section
  const groups = (admin ? [['Administration', [
    ...adminNavigation.map(({ key, label, icon, href }) => link(key, label, icon, href, key === adminSection)),
    link('account', 'Account', 'account', '/account', path === '/account'),
  ]]] : [
    ['Workspace', [
      action('account', 'Account', 'account', () => { onNavigate('account'); closeDrawer() }, path === '/'),
      dashboardRoles(user).length > 0 && link('dashboard', 'Dashboard', 'dashboard', '/dashboard', path === '/dashboard'),
      // Material Requests are Project-scoped (contract §7), so they are reached through Projects.
      canReadProjects(user) && link('projects', 'Projects', 'projects', '/projects', projectArea && !(contextProject && activeProjectArea)),
    ]],
    ['Current Project', contextProject ? [
      manager && projectLink('team', 'Team', 'users'),
      projectLink('tasks', 'Tasks', 'clipboardCheck'),
      projectLink('material-requests', 'Material Requests', 'catalog'),
      manager && projectLink('approvals', 'Approval Center', 'checkCircle'),
      canViewBuyerRfqs(user) && projectLink('rfqs', 'RFQs', 'rfq'),
    ] : []],
    ['Procurement', [
      canBrowseCatalog && action('catalog', 'Material Catalog', 'catalog', () => { onNavigate('catalog'); closeDrawer() }, path === '/catalog'),
      supplierAccess?.manage && link('supplier-catalog', 'Supplier Catalog', 'store', supplierManage, path === supplierManage),
      supplierAccess?.manage && isSupplierExperience(user) && link('supplier-listings', 'Material Listings', 'catalog', supplierListingsPath, path === supplierListingsPath),
      supplierAccess?.discover && link('find-suppliers', 'Find Suppliers', 'search', supplierRoot, supplierPath(path) && path !== supplierManage && path !== supplierListingsPath),
      supplierAccess?.manage && link('rfq-invitations', 'RFQ Invitations', 'rfq', '/supplier/rfqs', supplierRfqPath(path) || supplierQuotationPath(path)),
      ordersPath && link('orders', 'Purchase Orders', 'orders', ordersPath, Boolean(ordersArea)),
      deliveryPath && link('deliveries', 'Deliveries', 'delivery', deliveryPath, deliveryArea),
    ]],
    ['Communication', [
      link('notifications', 'Notifications', 'bell', '/notifications', path === '/notifications'),
      canReadMessages(user) && link('messages', 'Messages', 'mail', '/messages', messagesArea),
    ]],
  ]).map(([label, items]) => [label, items.filter(Boolean)]).filter(([, items]) => items.length > 0)
  const rail = collapsed && !compact
  const projectsParent = path.startsWith('/projects/') && canReadProjects(user)
  const currentPage = pageTitle?.path === path ? pageTitle.title : t(admin && adminSection ? adminNavigation.find(item => item.key === adminSection).label : pageContext(path, supplierManage))

  return (
    <div className={`app-shell${rail ? ' app-shell--rail' : ''}`}>
      <div id="primary-sidebar" ref={sidebar} inert={compact && !drawerOpen} onKeyDown={navigationKeys}
        className={`sidebar${drawerOpen ? ' sidebar--open' : ''}`}
        role={drawerOpen ? 'dialog' : 'complementary'} aria-modal={drawerOpen || undefined}
        aria-label={drawerOpen ? t('Workspace navigation') : undefined}>
        <div className="brand">
          <BrandMark />
          <span className="brand__text">
            <strong>{t("BuildPro")}</strong>
            <small>{t(admin ? "Administration" : "Procurement workspace")}</small>
          </span>
          {drawerOpen && <button type="button" ref={closeMenu} className="sidebar-close" aria-label={t("Close navigation")}
            onClick={closeDrawer}><Icon name="close" size={18} /></button>}
          {!compact && <button type="button" className="sidebar-collapse" aria-label={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')}
            aria-pressed={rail} onClick={() => setCollapsed(value => !value)}><Icon name={rail ? 'chevronRight' : 'chevronLeft'} size={18} /></button>}
        </div>

        <nav aria-label={t("Primary navigation")}>
          {groups.map(([label, items]) => <div className="nav-group" key={label}>
            <p className="nav-label">{t(label)}</p>
            <ul className="nav-list">
              {items.map(item => {
                const className = `nav-link${item.active ? ' nav-link--active' : ''}`
                const content = <><Icon name={item.icon} className="nav-link__icon" /><span className="nav-link__label">{t(item.label)}</span></>
                return <li key={item.key}>{item.href
                  ? <a className={className} aria-current={item.active ? 'page' : undefined} href={item.href} title={t(item.label)} onClick={followNavigationLink}>{content}</a>
                  : <button type="button" className={className} aria-current={item.active ? 'page' : undefined} title={t(item.label)} onClick={item.onClick}>{content}</button>}</li>
              })}
            </ul>
          </div>)}
        </nav>
      </div>

      <div className="shell-content" inert={drawerOpen}>
        <header className="topbar">
          {compact && <button
            type="button"
            className="menu-button"
            ref={menu}
            aria-controls="primary-sidebar"
            aria-label={t("Toggle navigation")}
            aria-haspopup="dialog"
            aria-expanded={drawerOpen}
            onClick={() => setDrawerPath(path)}
          >
            <Icon name="menu" />
          </button>}
          <nav className="topbar__breadcrumb" aria-label={t("Breadcrumb")}>
            <ol className="topbar__trail">
              <li><span className="topbar__context">{t("BuildPro Workspace")}</span></li>
              {projectsParent && <li><span className="topbar__divider" aria-hidden="true">/</span>
                <a href="/projects" onClick={followLink}>{t("Projects")}</a>
              </li>}
              <li><span className="topbar__divider" aria-hidden="true">/</span>
                <span className="topbar__current" aria-current="page" title={currentPage}><bdi>{currentPage}</bdi></span>
              </li>
            </ol>
          </nav>
          <div className="topbar__actions" ref={setActionTarget} />
          <div className="topbar__account">
            <span className="topbar__avatar" aria-hidden="true"><RecordImage kind="avatars" id={user.id} className="bp-avatar-photo" fallback={initials(user.fullName)} /></span>
            <span className="topbar__identity">
              <span className="topbar__user">{user.fullName}</span>
              <span className="topbar__role">{primaryRole(user.roles)}</span>
            </span>
          </div>
          {manager && <a className="auth-secondary topbar__notifications" href="/notifications" onClick={followLink}
            aria-label={unread > 0 ? t('Notifications ({count} unread)', { count: unread }) : t('Notifications')}>
            <Icon name="bell" size={18} />
            {unread > 0 && <span aria-hidden="true">{unread}</span>}
          </a>}
          <div className="appearance-controls">
            <ThemeSelector />
            <LanguageSwitcher className="topbar__language" />
          </div>
          <button className="auth-secondary topbar__signout" type="button" onClick={onLogout}><Icon name="logout" size={18} /><span>{t("Sign out")}</span></button>
        </header>

        <main className="main-content" ref={main} tabIndex={-1}>
          <WorkspaceChromeContext.Provider value={chrome}>{children}</WorkspaceChromeContext.Provider>
        </main>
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

const roleNames = { MANAGER: 'Manager', PROCUREMENT_OFFICER: 'Procurement Officer', SITE_ENGINEER: 'Site Engineer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }
const primaryRole = (roles = []) => roles.length === 0 ? t('Signed in') : roles.length === 1 ? t(roleNames[roles[0]] ?? 'Assigned role') : t('{role} +{count}', { role: t(roleNames[roles[0]] ?? 'Assigned role'), count: roles.length - 1 })
const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || 'BP'

// Display-only label for the top bar; routing and access stay in App.jsx.
function pageContext(path, manage) {
  if (path === '/' || path === '/account') return 'Account'
  if (path === '/dashboard') return 'Dashboard'
  if (path === '/catalog') return 'Material catalog'
  if (path === '/notifications') return 'Notifications'
  if (path === manage) return 'Supplier catalog'
  if (supplierPath(path)) return 'Find suppliers'
  if (supplierRfqPath(path)) return 'RFQ invitations'
  if (messagingRoute(path)) return 'Messages'
  if (deliveryRoute(path)) return 'Deliveries'
  const orders = purchaseOrderRoute(path)
  if (orders) return orders.rfqId ? 'Quotation comparison' : 'Purchase orders'
  if (quotationRoute(path)) return 'Quotations'
  if (buyerRfqPath(path)) return 'RFQs'
  if (path.startsWith('/tasks/')) return 'Tasks'
  if (path.startsWith('/material-requests/')) return 'Material requests'
  if (path === '/projects') return 'Projects'
  if (/^\/projects\/[^/]+\/tasks$/.test(path)) return 'Tasks'
  if (/^\/projects\/[^/]+\/material-requests$/.test(path)) return 'Material Requests'
  if (/^\/projects\/[^/]+\/rfqs$/.test(path)) return 'Project RFQs'
  if (/^\/projects\/[0-9a-f-]{36}$/i.test(path)) return 'Project details'
  if (path.startsWith('/projects/')) return 'Project unavailable'
  return 'Your workspace'
}

// Unread notification count for the top-bar indicator, read through the existing notification API.
// Failures only hide the indicator; the Notifications page remains the place where errors are shown.
function useUnreadCount(request, path) {
  const [count, setCount] = useState(0)
  const api = useMemo(() => request ? createNotificationApi(request) : null, [request])
  const read = useCallback(signal => api.count(signal).then(value => { if (!signal.aborted) setCount(value) }, () => {}), [api])
  const [changes, setChanges] = useState(0)
  useEffect(() => {
    const changed = () => setChanges(value => value + 1)
    window.addEventListener(notificationsChanged, changed)
    return () => window.removeEventListener(notificationsChanged, changed)
  }, [])
  useEffect(() => {
    if (!api) return undefined
    const controller = new AbortController()
    read(controller.signal)
    return () => controller.abort()
  }, [api, read, path, changes])
  return count
}
