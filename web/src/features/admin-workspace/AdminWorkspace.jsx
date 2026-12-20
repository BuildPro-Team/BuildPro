import { useMemo } from 'react'
import { adminLink, followLink } from '../../app/navigation.js'
import { t } from '../../i18n/i18n.js'
import { createAdminApi } from './adminApi.js'
import { AdminOverview } from './AdminOverview.jsx'
import { UserDetails, UserManagement } from './AdminUsers.jsx'
import { OrganizationManagement, OrganizationWorkspace } from './AdminOrganizations.jsx'
import { RolesPermissions, SystemSettings } from './AdminGovernance.jsx'
import { SystemMonitoring } from './AdminMonitoring.jsx'

export function AdminWorkspace({ auth, route }) {
  const source = useMemo(() => createAdminApi(auth.request), [auth.request])
  const viewer = auth.current.user
  const { section, id } = route
  return section === 'users' ? (id ? <UserDetails key={id} source={source} userId={id} viewerId={viewer.id} link={adminLink} /> : <UserManagement source={source} link={adminLink} />)
    : section === 'organizations' ? (id ? <OrganizationWorkspace key={id} source={source} organizationId={id} link={adminLink} /> : <OrganizationManagement source={source} link={adminLink} />)
    : section === 'roles' ? <RolesPermissions source={source} />
    : section === 'monitoring' ? <SystemMonitoring source={source} />
    : section === 'settings' ? <SystemSettings source={source} />
    : <AdminOverview source={source} viewer={viewer} link={adminLink} />
}

/** Non-Admin paths in a platform administrator session: administrators do not inherit business workspaces. */
export function AdminUnavailable() {
  return <section className="aw-page"><h1 tabIndex={-1}>{t('Page unavailable')}</h1>
    <p>{t('System Administrator accounts manage platform identities and organizations; business workspaces are not available to them.')}</p>
    <a className="aw-text-link" href="/admin" onClick={followLink}>{t('Back to Admin Dashboard')}</a></section>
}
