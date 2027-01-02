import { RecordImage } from '../components/RecordImage.jsx'
import { RecordImageContext } from '../components/RecordImageContext.js'
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { adminRoute, followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute, quotationRoute, buyerQuotationPath, supplierQuotationPath, projectArea } from '../app/navigation.js'
import { projectContext } from '../app/projectContext.js'
import { isEngineerExperience } from '../features/site-engineer-workspace/siteModel.js'
import { notificationsChanged } from '../features/manager-workspace/managerPresentation.js'
import { Symbol } from '../components/Symbol.jsx'
import { RailMark } from '../components/BrandTile.jsx'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher.jsx'
import { ThemeSelector } from '../components/ThemeSelector.jsx'
import { supplierManage, supplierRoot } from '../features/supplier-catalog/supplierValidation.js'
import { dashboardRoles } from '../features/dashboard/dashboardApi.js'
import { canManageProjects, canReadProjects } from '../features/project-management/projectValidation.js'
import { canReadMessages } from '../features/messaging/messagingApi.js'
import { createNotificationApi } from '../features/notifications/notificationApi.js'
import { canViewBuyerDeliveries } from '../features/delivery-receiving/deliveryApi.js'
import { canViewBuyerRfqs, canViewSupplierRfqs } from '../features/rfq-management/rfqApi.js'
import { PageChromeContext } from './pageChromeContext.js'
import { t } from '../i18n/i18n.js'

const compactNavigation = '(max-width: 820px)'

export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, supplierExperience = false, onNavigate, request, admin = false }) {
  const [drawerPath, setDrawerPath] = useState(null)
  const ordersPath = canViewSupplierRfqs(user) ? '/supplier/purchase-orders' : canViewBuyerRfqs(user) ? '/purchase-orders' : null
  const deliveryPath = canViewSupplierRfqs(user) ? '/supplier/deliveries' : canViewBuyerDeliveries(user) ? '/deliveries' : null
  const messagesArea = Boolean(messagingRoute(path))
  const deliveryArea = Boolean(deliveryRoute(path))
  const ordersArea = !deliveryArea && ordersPath && (path === ordersPath || path.startsWith(ordersPath + '/'))
  const area = projectArea(path)
  // Managers get the current Project's areas in the rail; the Project is taken from the path or the last one opened.
  const siteEngineer = isEngineerExperience(user)
  const contextProject = canManageProjects(user) || siteEngineer ? projectContext(path) : null
  const projectsActive = (path.startsWith('/projects') && !(contextProject && area)) || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || buyerQuotationPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)

  const [compact, setCompact] = useState(() => window.matchMedia(compactNavigation).matches)
  // The designs open on the 72px icon rail; the footer toggle expands it to the 240px labelled sidebar.
  const [collapsed, setCollapsed] = useState(true)
  const [trail, setTrail] = useState(null)
  const [actions, setActions] = useState(null)
  const unread = useUnreadCount(request, path)
  const sidebar = useRef(null)
  const menu = useRef(null)
  const closeMenu = useRef(null)
  const main = useRef(null)
  const previousPath = useRef(path)
  const wasDrawerOpen = useRef(false)
  const moveFocusOnResize = useRef(false)
  const drawerOpen = compact && drawerPath === path
  const closeDrawer = () => setDrawerPath(null)
  const chrome = useMemo(() => ({ setTrail, actions }), [actions])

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
  const adminArea = adminRoute(path)
  // Platform administrator sessions see only Admin destinations and their own notifications (server-enforced as well).
  const groups = admin ? [
    ['Administration', [
      link('admin-dashboard', 'Admin Dashboard', 'dashboard', '/admin', adminArea?.section === 'dashboard'),
      link('admin-users', 'Users', 'group', '/admin/users', adminArea?.section === 'users'),
      link('admin-organizations', 'Organizations', 'apartment', '/admin/organizations', adminArea?.section === 'organizations'),
      link('admin-roles', 'Roles & Permissions', 'visibility', '/admin/roles', adminArea?.section === 'roles'),
      link('admin-monitoring', 'Monitoring', 'schedule', '/admin/monitoring', adminArea?.section === 'monitoring'),
      link('admin-settings', 'Settings', 'layers', '/admin/settings', adminArea?.section === 'settings'),
    ]],
    ['Communication', [link('notifications', 'Notifications', 'notifications', '/notifications', path === '/notifications')]],
  ] : [
    ['Workspace', [
      action('account', 'Account', 'person', () => { onNavigate('account'); closeDrawer() }, path === '/'),
      dashboardRoles(user).length > 0 && link('dashboard', 'Dashboard', 'dashboard', '/dashboard', path === '/dashboard'),
      // Material Requests are Project-scoped (contract §7), so they are reached through Projects.
      canReadProjects(user) && link('projects', 'Projects', 'apartment', '/projects', projectsActive),
    ]],
    ['Current Project', contextProject ? [
      !siteEngineer && link('project-team', 'Team', 'group', `/projects/${contextProject}/team`, area?.area === 'team'),
      link('project-tasks', 'Tasks', 'assignment', `/projects/${contextProject}/tasks`, area?.area === 'tasks'),
      link('project-requests', 'Material Requests', 'inventory2', `/projects/${contextProject}/material-requests`, area?.area === 'material-requests'),
      !siteEngineer && link('project-approvals', 'Approval Center', 'taskAlt', `/projects/${contextProject}/approvals`, area?.area === 'approvals'),
      canViewBuyerRfqs(user) && link('project-rfqs', 'RFQs', 'requestQuote', `/projects/${contextProject}/rfqs`, area?.area === 'rfqs'),
    ] : []],
    ['Procurement', [
      canBrowseCatalog && action('catalog', 'Material Catalog', 'inventory2', () => { onNavigate('catalog'); closeDrawer() }, path === '/catalog'),
      supplierAccess?.manage && link('supplier-catalog', 'Supplier Catalog', 'storefront', supplierManage, path === supplierManage),
      supplierAccess?.manage && supplierExperience && link('supplier-listings', 'Material Listings', 'inventory2', `${supplierRoot}/listings`, path === `${supplierRoot}/listings`),
      supplierAccess?.discover && link('find-suppliers', 'Find Suppliers', 'travelExplore', supplierRoot, supplierPath(path) && path !== supplierManage),
      supplierAccess?.manage && link('rfq-invitations', 'RFQ Invitations', 'requestQuote', '/supplier/rfqs', supplierRfqPath(path) || supplierQuotationPath(path)),
      ordersPath && link('orders', 'Purchase Orders', 'receiptLong', ordersPath, Boolean(ordersArea)),
      deliveryPath && link('deliveries', 'Deliveries', 'localShipping', deliveryPath, deliveryArea),
    ]],
    ['Communication', [
      link('notifications', 'Notifications', 'notifications', '/notifications', path === '/notifications'),
      canReadMessages(user) && link('messages', 'Messages', 'forum', '/messages', messagesArea),
    ]],
  ].map(([label, items]) => [label, items.filter(Boolean)]).filter(([, items]) => items.length > 0)
  const rail = collapsed && !compact
  const role = primaryRoleCode(user.roles)
  const crumbs = trail ? trail.flatMap(item => item.workspace ? defaultTrail(path, role, admin).slice(0, -1) : [item]) : defaultTrail(path, role, admin)

  return (
    <RecordImageContext.Provider value={request}>
    <PageChromeContext.Provider value={chrome}>
    <div className={`app-shell${rail ? ' app-shell--rail' : ''}`}>
      <div id="primary-sidebar" ref={sidebar} inert={compact && !drawerOpen} onKeyDown={navigationKeys}
        className={`sidebar${drawerOpen ? ' sidebar--open' : ''}`}
        role={drawerOpen ? 'dialog' : 'complementary'} aria-modal={drawerOpen || undefined}
        aria-label={drawerOpen ? t('Workspace navigation') : undefined}>
        <div className="brand">
          <RailMark />
          <span className="brand__text">
            <strong>{t("BuildPro")}</strong>
            <small>{t("Procurement workspace")}</small>
          </span>
          {drawerOpen && <button type="button" ref={closeMenu} className="sidebar-close" aria-label={t("Close navigation")}
            onClick={closeDrawer}><Symbol name="close" size={20} /></button>}
        </div>

        <nav aria-label={t("Primary navigation")}>
          {groups.map(([label, items]) => <div className="nav-group" key={label}>
            <p className="nav-label">{t(label)}</p>
            <ul className="nav-list">
              {items.map(item => {
                const className = `nav-link${item.active ? ' nav-link--active' : ''}`
                const content = <><Symbol name={item.icon} filled={item.active} className="nav-link__icon" /><span className="nav-link__label">{t(item.label)}</span></>
                return <li key={item.key}>{item.href
                  ? <a className={className} aria-current={item.active ? 'page' : undefined} href={item.href} title={t(item.label)} onClick={followNavigationLink}>{content}</a>
                  : <button type="button" className={className} aria-current={item.active ? 'page' : undefined} title={t(item.label)} onClick={item.onClick}>{content}</button>}</li>
              })}
            </ul>
          </div>)}
        </nav>

        <div className="sidebar__footer">
          {!compact && <button type="button" className="sidebar-collapse" aria-label={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')}
            aria-pressed={rail} title={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')} onClick={() => setCollapsed(value => !value)}>
            <Symbol name="dockToRight" size={20} /><span className="sidebar-collapse__label" aria-hidden="true">{t('Collapse')}</span>
          </button>}
          <div className="sidebar__identity">
            <a className="sidebar__avatar" href={admin ? '/account' : '/'} onClick={followLink} aria-label={t('Your account')}>
              <RecordImage kind="avatars" id={user.id} className="bp-avatar-photo" fallback={initials(user.fullName)} />
            </a>
            <span className="sidebar__person">
              <span className="sidebar__name">{user.fullName}</span>
              <span className="sidebar__role">{primaryRole(user.roles)}</span>
            </span>
          </div>
        </div>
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
            <Symbol name="menu" size={22} />
          </button>}
          <nav className="topbar__breadcrumb" aria-label={t('Breadcrumb')}>
            <ol>
              <li className="topbar__context">{t("BuildPro")}</li>
              {crumbs.map((crumb, index) => {
                const last = index === crumbs.length - 1
                return <li key={index} className={last ? 'topbar__current' : 'topbar__step'}>
                  <Symbol name="chevronRight" size={16} className="topbar__divider" />
                  {crumb.href && !last
                    ? <a href={crumb.href} onClick={followLink} aria-label={crumb.ariaLabel}><bdi>{crumb.label}</bdi></a>
                    : <span aria-current={last ? 'page' : undefined}><bdi>{crumb.label}</bdi></span>}
                </li>
              })}
            </ol>
          </nav>
          <div className="topbar__tools">
            <a className="topbar__icon-button" href="/notifications" onClick={followLink}
              aria-label={unread > 0 ? t('Notifications ({count} unread)', { count: unread }) : t('Notifications')}>
              <Symbol name="notifications" size={20} />
              {unread > 0 && <span className="topbar__dot" aria-hidden="true" />}
            </a>
            {role && <span className="topbar__role-chip"><span className="topbar__role-dot" aria-hidden="true" />{t(roleNames[role])}</span>}
            <div className="topbar__actions" ref={setActions} />
            <ThemeSelector />
            <LanguageSwitcher className="topbar__language" />
            <button className="topbar__signout" type="button" onClick={onLogout}><Symbol name="logout" size={18} /><span>{t("Sign out")}</span></button>
          </div>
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
    </PageChromeContext.Provider>
    </RecordImageContext.Provider>
  )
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

const businessRoles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER', 'SUPPLIER']
const roleNames = { MANAGER: 'Manager', PROCUREMENT_OFFICER: 'Procurement Officer', SITE_ENGINEER: 'Site Engineer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }
const workspaceNames = { MANAGER: 'Manager Workspace', PROCUREMENT_OFFICER: 'Procurement Officer Workspace', SITE_ENGINEER: 'Site Engineer Workspace', SUPPLIER: 'Supplier Workspace', SYSTEM_ADMINISTRATOR: 'Administration Workspace' }
const primaryRoleCode = (roles = []) => businessRoles.find(role => roles.includes(role)) ?? (roles.includes('SYSTEM_ADMINISTRATOR') ? 'SYSTEM_ADMINISTRATOR' : null)
const primaryRole = (roles = []) => roles.length === 0 ? t('Signed in') : roles.length === 1 ? t(roleNames[roles[0]] ?? 'Assigned role') : t('{role} +{count}', { role: t(roleNames[roles[0]] ?? 'Assigned role'), count: roles.length - 1 })
const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || 'BP'

// Display-only breadcrumb; routing and access stay in App.jsx. Pages may replace it with usePageTrail(); a
// { workspace: true } item stands for the viewer's role workspace segment.
function defaultTrail(path, role, admin) {
  const page = t(pageContext(path, supplierManage, admin))
  return role ? [{ label: t(workspaceNames[role]) }, { label: page }] : [{ label: page }]
}

const adminPages = { dashboard: 'Admin Dashboard', users: 'User Management', organizations: 'Organization Management', roles: 'Roles & Permissions', monitoring: 'System Monitoring', settings: 'System Settings' }
// Admin page names appear only in platform administrator sessions; other sessions see the generic fallback.
function pageContext(path, manage, adminSession) {
  const admin = adminSession ? adminRoute(path) : null
  if (admin) return adminPages[admin.section]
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
  if (path.startsWith('/projects')) return 'Projects'
  return 'Your workspace'
}
