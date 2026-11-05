import { useEffect } from 'react'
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
  const roles = auth.current.user.roles
  const catalogAllowed = canBrowseCatalog(roles)
  const canManageCatalog = roles.includes('PROCUREMENT_OFFICER')

  useEffect(() => {
    if (path === '/catalog' && !catalogAllowed) navigate('/', { replace: true })
  }, [path, catalogAllowed])

  const onNavigate = view => navigate(view === 'catalog' ? '/catalog' : '/')

  return <AppLayout user={auth.current.user} onLogout={auth.logout} path={path} canBrowseCatalog={catalogAllowed} onNavigate={onNavigate}>
    {auth.error && <p role="status">Your session could not be rechecked. Your account is kept; server access checks still apply.</p>}
    {path === '/' ? <AccountPage current={auth.current} onCheck={auth.retry} />
      : path === '/catalog' ? (catalogAllowed
          ? <MaterialCatalogPage key={canManageCatalog ? 'manage' : 'read'} canManage={canManageCatalog} onSessionExpired={auth.retry} />
          : <AccountPage current={auth.current} onCheck={auth.retry} />)
        : path.startsWith('/projects') ? <ProjectWorkspace auth={auth} path={path} />
          : <section><h1>Page unavailable</h1><a href="/" onClick={followLink}>Back to account</a></section>}
  </AppLayout>
}
