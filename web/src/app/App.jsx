import { useState } from 'react'
import { AppLayout } from '../layouts/AppLayout.jsx'
import { AuthenticationGate } from '../features/authentication/AuthenticationGate.jsx'
import { AccountPage } from '../features/authentication/AccountPage.jsx'
import { ProjectWorkspace } from '../features/project-management/ProjectWorkspace.jsx'
import { MaterialCatalogPage } from '../features/material-management/MaterialCatalogPage.jsx'
import { canBrowseCatalog } from '../features/material-management/catalogViewModel.js'
import { followLink, navigate, usePath } from './navigation.js'

export default function App() {
  return <AuthenticationGate>{auth => <PrivateWorkspace key={auth.generation} auth={auth} />}</AuthenticationGate>
}

function PrivateWorkspace({ auth }) {
  const path = usePath()
  // Catalog retains its existing account-local view contract. Projects retains
  // path/history/deep links; the auth generation owns both private lifetimes.
  const [view, setView] = useState('account')
  const catalogAllowed = canBrowseCatalog(auth.current.user.roles)
  const catalogManageAllowed = auth.current.user.roles.includes('PROCUREMENT_OFFICER')
  const activeView = path.startsWith('/projects') ? 'projects' : catalogAllowed ? view : 'account'
  const onNavigate = next => { setView(next); navigate('/') }
  return <AppLayout user={auth.current.user} onLogout={auth.logout} path={path}
    activeView={activeView} canBrowseCatalog={catalogAllowed} onNavigate={onNavigate}>
    {auth.error && <p role="status">Your session could not be rechecked. Your account is kept; server access checks still apply.</p>}
    {path === '/' ? activeView === 'catalog'
      ? <MaterialCatalogPage key={catalogManageAllowed ? 'manage' : 'read'} canManage={catalogManageAllowed} onSessionExpired={auth.retry} />
      : <AccountPage current={auth.current} onCheck={auth.retry} />
      : path.startsWith('/projects') ? <ProjectWorkspace auth={auth} path={path} />
        : <section><h1>Page unavailable</h1><a href="/" onClick={followLink}>Back to account</a></section>}
  </AppLayout>
}
