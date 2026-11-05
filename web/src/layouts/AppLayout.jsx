import { useState } from 'react'

export function AppLayout({ activeView, canBrowseCatalog, children, user, onLogout, onNavigate }) {
  const [navigationOpen, setNavigationOpen] = useState(false)
  const primaryNavigation = [
    { id: 'account', label: 'Account', enabled: true },
    { id: 'catalog', label: 'Material Catalog', enabled: canBrowseCatalog },
    { id: 'projects', label: 'Projects & Tasks', enabled: false },
    { id: 'requests', label: 'Material Requests', enabled: false },
    { id: 'rfqs', label: 'RFQs & Quotations', enabled: false },
    { id: 'orders', label: 'Purchase Orders', enabled: false },
    { id: 'deliveries', label: 'Deliveries', enabled: false },
  ]

  return (
    <div className="app-shell">
      <aside className={`sidebar ${navigationOpen ? 'sidebar--open' : ''}`}>
        <div className="brand">
          <span className="brand__mark" aria-hidden="true">BP</span>
          <span>
            <strong>BuildPro</strong>
            <small>Procurement workspace</small>
          </span>
        </div>

        <nav aria-label="Primary navigation">
          <p className="nav-label">Workspace</p>
          <ul className="nav-list">
            {primaryNavigation.map(item => (
              <li key={item.id}>
                <button
                  type="button"
                  className={activeView === item.id ? 'nav-link nav-link--active' : 'nav-link'}
                  aria-current={activeView === item.id ? 'page' : undefined}
                  disabled={!item.enabled}
                  onClick={() => { onNavigate(item.id); setNavigationOpen(false) }}
                >
                  <span className="nav-link__dot" aria-hidden="true" />
                  {item.label}
                </button>
              </li>
            ))}
          </ul>
        </nav>

        <div className="sidebar__note">
          <span className="eyebrow eyebrow--dark">Foundation milestone</span>
          <p>Business modules will be available as they are released.</p>
        </div>
      </aside>

      <div className="shell-content">
        <header className="topbar">
          <button
            type="button"
            className="menu-button"
            aria-label="Toggle navigation"
            aria-expanded={navigationOpen}
            onClick={() => setNavigationOpen((isOpen) => !isOpen)}
          >
            <span />
            <span />
            <span />
          </button>
          <div>
            <span className="topbar__context">Signed in</span>
            <strong>{activeView === 'catalog' ? 'Material catalog' : 'Your workspace'}</strong>
          </div>
          <span className="topbar__user">{user.fullName}</span>
          <button className="auth-secondary" type="button" onClick={onLogout}>Sign out</button>
        </header>

        <main className="main-content">{children}</main>
      </div>

      {navigationOpen && (
        <button
          className="sidebar-backdrop"
          type="button"
          aria-label="Close navigation"
          onClick={() => setNavigationOpen(false)}
        />
      )}
    </div>
  )
}
