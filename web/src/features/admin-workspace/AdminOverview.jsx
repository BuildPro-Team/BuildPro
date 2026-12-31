import { useCallback } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Eyebrow, Failure, Loading } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { accountStatuses, businessRoles, organizationTypes, percent, platformRole, roleNames, statusNames, typeNames } from './adminModel.js'
import { DataSourceTag, IllustrativeTag, SiteVisual } from './AdminKit.jsx'
import { followAdminLink } from './adminHelpers.js'

const workspaces = [
  ['group', 'Identity Management', 'Inspect accounts, roles and lifecycle state.', 'users'],
  ['apartment', 'Organization Governance', 'Construction company and supplier tenant directory.', 'organizations'],
  ['visibility', 'Access Governance', 'Explore the fixed roles and the operation matrix.', 'roles'],
  ['schedule', 'Platform Observatory', 'Sanitized platform events and telemetry status.', 'monitoring'],
]
const share = (part, total) => { const value = percent(part, total); return value === null ? '—' : `${value}%` }

/** AD-01 · Admin Dashboard. Aggregate identity and tenant counts from the read-only Admin API; no tenant business data. */
export function AdminOverview({ source, viewer, link }) {
  const load = useCallback(signal => source.dashboard(signal), [source])
  const read = useProjectRead(load)
  const data = read.data
  const metrics = data ? [
    ['Total accounts', data.totalAccounts, t('accounts')],
    ['Active accounts', data.accountStatuses.ACTIVE, share(data.accountStatuses.ACTIVE, data.totalAccounts)],
    ['Total organizations', data.totalOrganizations, t('tenants')],
    ['Active organizations', data.organizationStatuses.ACTIVE, share(data.organizationStatuses.ACTIVE, data.totalOrganizations)],
  ] : []
  return <div className="aw-page">
    <section className="ad-hero" aria-labelledby="admin-title">
      <div className="ad-hero__text">
        <Eyebrow>{t('Platform Governance')}</Eyebrow>
        <h1 id="admin-title" tabIndex={-1}>{viewer ? t('Welcome, {name}', { name: viewer.fullName }) : t('Platform Command Center')}</h1>
        <p className="aw-lede">{t('Stewardship of registered construction companies, supplier organizations, user identities and fixed access policies. Business records stay inside each tenant.')}</p>
        <p className="aw-meta-row"><DataSourceTag source={source} /></p>
      </div>
      <figure className="ad-hero__media">
        <SiteVisual visual={{ set: 'photo', name: 'roleManager' }} priority sizes="(max-width: 1100px) 100vw, 40vw" icon="apartment" />
        <figcaption><IllustrativeTag /><span className="aw-label ad-on-dark">{t('System Administrator')}</span><strong>{t('Identity & tenant control')}</strong></figcaption>
      </figure>
    </section>
    {read.status === 'loading' ? <Loading label={t('platform metrics')} />
      : read.status === 'error' ? <Failure error={read.error} onRetry={read.reload} />
      : <>
        <dl className="ad-metrics" aria-label={t('Platform overview metrics')}>
          {metrics.map(([label, value, detail]) => <div key={label}><dt>{t(label)}</dt><dd><span className="aw-mono">{formatNumber(value)}</span><span className="aw-small aw-muted"> {detail}</span></dd></div>)}
        </dl>
        <p className="aw-small aw-muted">{t('Active means the account lifecycle status is active. It does not mean the person is online.')}</p>
        <section className="ad-intel" aria-label={t('Governance intelligence')}>
          <article className="aw-card aw-card--pad">
            <p className="aw-label">{t('01 · Organization landscape')}</p><h2>{t('Construction vs. suppliers')}</h2>
            <div className="ad-landscape">{organizationTypes.map(type => <div key={type} className={`ad-landscape__item ad-landscape__item--${type.toLowerCase()}`}>
              <span className="aw-small">{t(typeNames[type])}</span><span className="aw-mono aw-figure">{formatNumber(data.organizationTypes[type])}</span>
              <span className="aw-small aw-muted">{t('{share} of organizations', { share: share(data.organizationTypes[type], data.totalOrganizations) })}</span></div>)}</div>
            <p className="aw-small aw-muted">{t('{active} active · {inactive} inactive', { active: formatNumber(data.organizationStatuses.ACTIVE), inactive: formatNumber(data.organizationStatuses.INACTIVE) })}</p>
          </article>
          <article className="aw-card aw-card--pad">
            <p className="aw-label">{t('02 · Account health')}</p><h2>{t('Lifecycle status distribution')}</h2>
            <p className="aw-small aw-muted">{t('Reflects account lifecycle states, not live security telemetry.')}</p>
            <ul className="ad-bars">{accountStatuses.map(key => <li key={key}><span className="aw-small">{t(statusNames[key])}</span>
              <span className={`ad-bar ad-bar--${key.toLowerCase()}`} aria-hidden="true"><span style={{ inlineSize: `${percent(data.accountStatuses[key], data.totalAccounts) ?? 0}%` }} /></span>
              <span className="aw-mono">{formatNumber(data.accountStatuses[key])}</span></li>)}</ul>
          </article>
          <article className="aw-card aw-card--pad">
            <p className="aw-label">{t('03 · Role distribution')}</p><h2>{t('Overlapping assignments')}</h2>
            <p className="aw-small aw-muted">{t('People may hold several roles, so assignments can exceed the number of accounts.')}</p>
            <ul className="ad-roles">{[platformRole, ...businessRoles].map(role => <li key={role}><span>{t(roleNames[role])}</span><span className="aw-mono">{formatNumber(data.roleAssignments[role])}</span></li>)}</ul>
          </article>
        </section>
      </>}
    <section className="ad-nav" aria-label={t('Administrative workspaces')}>
      {workspaces.map(([icon, title, text, path]) => <a key={path} className="ad-nav__card" href={link(path)} onClick={followAdminLink}>
        <span className="ad-nav__icon" aria-hidden="true"><Symbol name={icon} size={22} /></span>
        <h3>{t(title)}</h3><p className="aw-small aw-muted">{t(text)}</p><span className="ad-nav__go" aria-hidden="true"><Symbol name="arrowForward" size={16} /></span></a>)}
    </section>
  </div>
}
