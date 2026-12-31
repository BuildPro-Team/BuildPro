import { t } from '../../i18n/i18n.js'
import { Pill } from '../manager-workspace/ManagerKit.jsx'
import { IllustrativeTag, SiteVisual } from '../site-engineer-workspace/SiteVisual.jsx'
import { organizationCover, roleNames, statusNames, typeNames } from './adminModel.js'
import './admin-workspace.css'

const statusTone = { ACTIVE: 'success', INACTIVE: 'neutral', SUSPENDED: 'error' }

export const AccountStatus = ({ status }) => <Pill tone={statusTone[status] ?? 'neutral'}>{t(statusNames[status] ?? status)}</Pill>
export const RoleBadges = ({ roles }) => <ul className="aw-badges" aria-label={t('Assigned roles')}>{roles.map(role =>
  <li key={role}><Pill tone={role === 'SYSTEM_ADMINISTRATOR' ? 'accent' : 'primary'}>{t(roleNames[role] ?? role)}</Pill></li>)}</ul>
export const IdentityKind = ({ user }) => user.organization
  ? <Pill tone="info">{t('Business account')}</Pill> : <Pill tone="accent">{t('Platform account')}</Pill>
export const OrgType = ({ type }) => <Pill tone={type === 'SUPPLIER' ? 'warning' : 'primary'}>{t(typeNames[type] ?? type)}</Pill>

export const ProposedTag = () => <span className="ad-proposed">{t('Proposed')}</span>

export function OrganizationVisual({ organization, className = '', sizes, priority }) {
  return <div className={`ad-cover ${className}`}>
    <SiteVisual visual={organizationCover(organization)} sizes={sizes} priority={priority} icon={organization?.type === 'SUPPLIER' ? 'storefront' : 'apartment'} />
    <IllustrativeTag />
  </div>
}
export { SiteVisual, IllustrativeTag }

/** Label for the live data source. */
export const DataSourceTag = ({ source }) => <Pill tone="outline" mono>{t(source?.kind === 'illustrative' ? 'Data: illustrative sample' : 'Data: live')}</Pill>
