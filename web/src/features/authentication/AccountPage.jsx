import { RecordImage } from '../../components/RecordImage.jsx'
import { t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { RoleBanner, RoleIcon } from '../../components/RoleBanner.jsx'
import { roleIdentity } from '../../components/visualAssets.js'
const roleNames = { MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }

// Account landing: a role-specific cover (same RoleBanner system as the dashboards), then role introductions
// beside the existing account-access details. The cover photo is decorative; the heading carries the meaning.
export function AccountPage({ current, onCheck }) {
  const roles = current.user.roles
  const introduced = roles.filter(role => roleIdentity(role))
  const organization = Boolean(current.user.organizationId)
  return <section className="account-page" aria-labelledby="account-title">
    <RoleBanner role={introduced[0]} variant="cover" className="account-cover" sizes="(max-width: 820px) 100vw, min(1040px, 100vw - 288px)">
      <span className="eyebrow">{t("Your account")}</span>
      <h1 id="account-title">{t("Welcome,")}{' '}<span className="account-cover__name">{current.user.fullName}</span></h1>
      <p>{t("You’re signed in to BuildPro.")}</p>
      <ul className="account-cover__meta" aria-label={t("Account summary")}>
        <li><Icon name={organization ? 'building' : 'account'} size={16} />{organization ? t('Organization account') : t('Platform account')}</li>
        <li><Icon name="users" size={16} />{t(roles.length === 1 ? '{count} role' : '{count} roles', { count: roles.length })}</li>
      </ul>
    </RoleBanner>
    <div className="account-layout">
      {introduced.length > 0 && <section className="account-roles-section" aria-labelledby="account-roles-title">
        <h2 id="account-roles-title" className="account-section-title">{t("Your roles in BuildPro")}</h2>
        <ul className="account-role-cards">
          {introduced.map(role => <li key={role} className="account-role-card">
            <RoleIcon role={role} />
            <div><h3>{t(roleIdentity(role).label)}</h3><p>{t(roleIdentity(role).summary)}</p></div>
          </li>)}
        </ul>
      </section>}
      <article className="account-card"><h2>{t("Account access")}</h2>
        <RecordImage kind="avatars" id={current.user.id} className="bp-record-mark" alt={t('Profile image')} edit />
        <RecordImage kind="organizations" id={current.user.organizationId} className="bp-record-mark" alt={t('Organization logo')} /><p>{organization ? t('Organization account') : t('Platform account')}</p><ul className="account-roles" aria-label={t("Assigned roles")}>{roles.map(role => <li key={role}>{t(roleNames[role]) ?? t('Assigned role')}</li>)}</ul><p>{t("Your available actions depend on your role and access to each project or resource. Business modules will appear here as they become available.")}</p><button className="auth-secondary" onClick={onCheck}><Icon name="refresh" size={16} />{t("Check session")}</button></article>
    </div>
  </section>
}
