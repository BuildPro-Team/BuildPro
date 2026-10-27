import { useState } from 'react'

const primaryNavigation = [
  'Account',
  'Projects & Tasks',
  'Material Requests',
  'RFQs & Quotations',
  'Purchase Orders',
  'Deliveries',
]

export function AppLayout({ children, user, onLogout }) {
  const [navigationOpen, setNavigationOpen] = useState(false)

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
            {primaryNavigation.map((item, index) => (
              <li key={item}>
                <button
                  type="button"
                  className={index === 0 ? 'nav-link nav-link--active' : 'nav-link'}
                  aria-current={index === 0 ? 'page' : undefined}
                  disabled={index !== 0}
                >
                  <span className="nav-link__dot" aria-hidden="true" />
                  {item}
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
            <strong>Your workspace</strong>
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
