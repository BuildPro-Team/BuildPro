import { useState } from 'react'
import { AppLayout } from '../layouts/AppLayout.jsx'
import { AuthenticationGate } from '../features/authentication/AuthenticationGate.jsx'
import { AccountPage } from '../features/authentication/AccountPage.jsx'
import { MaterialCatalogPage } from '../features/material-management/MaterialCatalogPage.jsx'
import { canBrowseCatalog } from '../features/material-management/catalogViewModel.js'

function AuthenticatedWorkspace({ auth }) {
  const [view, setView] = useState('account')
  const catalogAllowed = canBrowseCatalog(auth.current.user.roles)
  const catalogManageAllowed = auth.current.user.roles.includes('PROCUREMENT_OFFICER')
  const activeView = catalogAllowed ? view : 'account'
  const catalogCapability = catalogManageAllowed ? 'manage' : 'read'
  return <AppLayout activeView={activeView} canBrowseCatalog={catalogAllowed} user={auth.current.user} onLogout={auth.logout} onNavigate={setView}>{activeView === 'catalog' ? <MaterialCatalogPage key={catalogCapability} canManage={catalogManageAllowed} onSessionExpired={auth.retry} /> : <AccountPage current={auth.current} onCheck={auth.retry} />}</AppLayout>
}

export default function App() {
  return <AuthenticationGate>{auth => <AuthenticatedWorkspace auth={auth} />}</AuthenticationGate>
}
