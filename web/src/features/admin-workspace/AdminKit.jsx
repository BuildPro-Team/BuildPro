import { Symbol } from '../../components/Symbol.jsx'
import { t } from '../../i18n/i18n.js'
import { Pill } from '../manager-workspace/ManagerKit.jsx'
import { IllustrativeTag, SiteVisual } from '../site-engineer-workspace/SiteVisual.jsx'
import { organizationCover, roleNames, statusNames, typeNames } from './adminModel.js'
import './admin-workspace.css'

// Shared presentation for the System Administrator screens. Screens read through a `source` (the read-only Admin API,
// or synthetic fixtures in the local preview) and grant nothing. Mutations stay unavailable until authorized APIs exist.

const statusTone = { ACTIVE: 'success', INACTIVE: 'neutral', SUSPENDED: 'error' }

export const AccountStatus = ({ status }) => <Pill tone={statusTone[status] ?? 'neutral'}>{t(statusNames[status] ?? status)}</Pill>
export const RoleBadges = ({ roles }) => <ul className="aw-badges" aria-label={t('Assigned roles')}>{roles.map(role =>
  <li key={role}><Pill tone={role === 'SYSTEM_ADMINISTRATOR' ? 'accent' : 'primary'}>{t(roleNames[role] ?? role)}</Pill></li>)}</ul>
export const IdentityKind = ({ user }) => user.organization
  ? <Pill tone="info">{t('Business account')}</Pill> : <Pill tone="accent">{t('Platform account')}</Pill>
export const OrgType = ({ type }) => <Pill tone={type === 'SUPPLIER' ? 'warning' : 'primary'}>{t(typeNames[type] ?? type)}</Pill>

/** Explicit, non-dismissible state for operations that have no authorized backend contract yet. */
export function IntegrationRequired({ title = 'Backend integration required', children }) {
  return <div className="ad-integration" role="note">
    <Symbol name="lock" size={18} />
    <div><p className="aw-strong">{t(title)}</p><p className="aw-small">{children ?? t('No authorized Admin API exists for this operation yet, so it cannot be performed. Nothing is saved.')}</p></div>
  </div>
}

export const ProposedTag = () => <span className="ad-proposed">{t('Proposed')}</span>

export function OrganizationVisual({ organization, className = '', sizes, priority }) {
  return <div className={`ad-cover ${className}`}>
    <SiteVisual visual={organizationCover(organization)} sizes={sizes} priority={priority} icon={organization?.type === 'SUPPLIER' ? 'storefront' : 'apartment'} />
    <IllustrativeTag />
  </div>
}
export { SiteVisual, IllustrativeTag }

/** Data-source label: the live Admin API or the preview's synthetic sample. */
export const DataSourceTag = ({ source }) => <Pill tone="outline" mono>{source?.kind === 'live' ? t('Data: live') : t('Data: illustrative sample')}</Pill>
