import { useCallback, useState } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Eyebrow, Pill } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { roleNames } from './adminModel.js'
import { matrixRoles, policyRows, roleProfiles } from './policyMatrix.js'
import { IllustrativeTag, ProposedTag, SiteVisual } from './AdminKit.jsx'

const cellMeta = { allowed: ['checkCircle', 'Allowed (scoped)'], own: ['person', 'Own or assigned'], read: ['visibility', 'Read-only'], none: ['close', 'Not granted'], proposed: ['schedule', 'Proposed'] }
const shortRole = { SYSTEM_ADMINISTRATOR: 'Sys Admin', MANAGER: 'Manager', SITE_ENGINEER: 'Site Eng.', PROCUREMENT_OFFICER: 'Procurement', SUPPLIER: 'Supplier' }

/** AD-06 · Roles & Permissions. Read-only explorer; roles and permissions are fixed in code and server-enforced. */
export function RolesPermissions({ source }) {
  const [role, setRole] = useState('MANAGER')
  const profile = roleProfiles[role]
  const load = useCallback(signal => source.dashboard(signal), [source])
  const assigned = useProjectRead(load).data?.roleAssignments[role] ?? null
  const groups = [...new Set(policyRows.map(row => row.group))]
  return <div className="aw-page">
    <section className="aw-banner aw-banner--plain" aria-labelledby="roles-title">
      <div className="aw-banner__text"><Eyebrow>{t('Role explorer')}</Eyebrow><h1 id="roles-title" tabIndex={-1}>{t('Roles & Permissions')}</h1>
        <p className="aw-lede">{t('Five fixed roles are defined in code. Business permissions and System Administrator access are enforced by the server; roles and permission definitions cannot be edited.')}</p></div>
    </section>
    <div className="ad-explorer">
      <div className="ad-role-picker" role="group" aria-label={t('Choose a role')}>{matrixRoles.map(key => <button key={key} type="button" aria-pressed={role === key} onClick={() => setRole(key)}>
        <span className="aw-strong">{t(roleNames[key])}</span><span className="aw-small aw-muted">{t(roleProfiles[key].scope)}</span>
        {roleProfiles[key].status === 'proposed' && <ProposedTag />}</button>)}</div>
      <section className="aw-card aw-card--pad ad-role-panel" aria-labelledby="role-panel-title" aria-live="polite">
        <p className="aw-label">{t(profile.scope)}</p>
        <h2 id="role-panel-title">{t(roleNames[role])} {profile.status === 'proposed' ? <ProposedTag /> : <Pill tone="success">{t('Verified')}</Pill>}</h2>
        <p className="aw-figure-sm"><span className="aw-mono">{assigned === null ? '—' : formatNumber(assigned)}</span> <span className="aw-small aw-muted">{t('assigned accounts')}</span></p>
        <h3 className="aw-section-title">{t('Responsibilities')}</h3><p>{t(profile.summary)}</p>
        <h3 className="aw-section-title">{t('Authorization boundary')}</h3><p>{t(profile.boundary)}</p>
        <div className="ad-boundary"><Symbol name="lock" size={18} /><p className="aw-small">{t('Permissions cannot be edited in the interface. System Administrator does not inherit business-role access.')}</p></div>
      </section>
    </div>
    <section className="aw-card" aria-labelledby="matrix-title">
      <header className="aw-card__header aw-card--pad"><div><h2 id="matrix-title">{t('Operation matrix')}</h2>
        <p className="aw-small aw-muted">{t('Verified rows come from server role gates and implemented policies, including the Admin API; proposed rows need future Admin APIs. The selected role is highlighted.')}</p></div>
        <ul className="aw-legend">{Object.entries(cellMeta).map(([key, [icon, label]]) => <li key={key}><span className={`ad-cell ad-cell--${key}`}><Symbol name={icon} size={14} /></span>{t(label)}</li>)}</ul></header>
      <div className="aw-table-wrap aw-matrix ad-matrix-wrap"><table className="aw-table ad-matrix">
        <caption className="sr-only">{t('Operation matrix')}</caption>
        <thead><tr><th scope="col" className="aw-sticky">{t('Operation and scope')}</th><th scope="col">{t('Evidence')}</th>
          {matrixRoles.map(key => <th key={key} scope="col" className={key === role ? 'ad-col--active' : undefined}>{t(shortRole[key])}</th>)}</tr></thead>
        {groups.map(group => <tbody key={group}><tr className="ad-matrix__group"><th scope="rowgroup" colSpan={matrixRoles.length + 2}>{t(group)}</th></tr>
          {policyRows.filter(row => row.group === group).map(row => <tr key={row.operation}>
            <th scope="row" className="aw-sticky"><span className="aw-strong aw-block">{t(row.operation)}</span><span className="aw-small aw-muted">{t(row.scope)}</span></th>
            <td>{row.evidence === 'verified' ? <Pill tone="success">{t('Verified')}</Pill> : <ProposedTag />}</td>
            {matrixRoles.map(key => { const [icon, label] = cellMeta[row.cells[key]]
              return <td key={key} className={key === role ? 'ad-col--active' : undefined}><span className={`ad-cell ad-cell--${row.cells[key]}`} title={t(label)}><Symbol name={icon} size={14} /><span className="sr-only">{t(label)}</span></span></td> })}
          </tr>)}</tbody>)}
      </table></div>
    </section>
  </div>
}

const sections = [['identity', 'A · Platform identity'], ['authentication', 'B · Authentication architecture'], ['governance', 'C · Access governance'], ['readiness', 'D · Configuration readiness']]
const readiness = [
  ['Core authentication and role policies', 'Enforced by the ASP.NET Core API and domain rules.', 'implemented'],
  ['Read-only Admin directory API', 'Platform metrics, users and organizations for active organization-less System Administrators.', 'implemented'],
  ['Account role, account status and organization changes', 'Confirmed, revision-checked Admin API changes for business accounts and organizations; platform accounts stay with the operator tool.', 'implemented'],
  ['Session timeout configuration', 'Idle and absolute session expiry exist; runtime editing is not exposed.', 'readonly'],
  ['Credential provisioning mode', 'Invitation links versus temporary passwords awaits a product decision.', 'approval'],
  ['Audit log retention and archival', 'Observability storage and retention are outside current endpoints.', 'missing'],
]
const readinessMeta = { implemented: ['success', 'Implemented'], readonly: ['primary', 'Implemented · read-only'], approval: ['warning', 'Requires product approval'], missing: ['neutral', 'Not configured · backend required'] }

/** AD-08 · System Settings. Read-only architecture reference; no settings can be changed here. */
export function SystemSettings() {
  return <div className="aw-page">
    <section className="aw-banner aw-banner--plain" aria-labelledby="settings-title">
      <div className="aw-banner__text"><Eyebrow>{t('Architecture')}</Eyebrow><h1 id="settings-title" tabIndex={-1}>{t('System Settings')}</h1>
        <p className="aw-lede">{t('Read-only platform specification and configuration readiness. No secrets or runtime keys are shown.')}</p></div>
    </section>
    <div className="ad-settings">
      <nav className="ad-settings__nav" aria-label={t('Settings sections')}><ul>{sections.map(([key, label]) => <li key={key}><a href={`#settings-${key}`} onClick={event => {
        event.preventDefault(); const target = document.getElementById(`settings-${key}`); target?.scrollIntoView({ block: 'start' }); target?.focus({ preventScroll: true }) }}>{t(label)}</a></li>)}</ul></nav>
      <div className="ad-settings__body">
        <section id="settings-identity" tabIndex={-1} className="aw-card ad-settings__section ad-settings__identity" aria-labelledby="settings-identity-title">
          <div className="aw-card--pad"><p className="aw-label">{t('A · Platform identity')}</p><h2 id="settings-identity-title">{t('BuildPro construction procurement platform')}</h2>
            <p>{t('Clean Architecture platform serving construction companies and supplier organizations.')}</p>
            <dl className="aw-facts"><div className="aw-kv"><dt>{t('Backend and data')}</dt><dd>ASP.NET Core · PostgreSQL · EF Core</dd></div>
              <div className="aw-kv"><dt>{t('Clients')}</dt><dd>{t('React Web · Flutter Mobile')}</dd></div></dl></div>
          <figure className="ad-settings__media"><SiteVisual visual={{ set: 'arch', name: 'skylineTower' }} sizes="(max-width: 1100px) 100vw, 30vw" icon="apartment" /><IllustrativeTag /></figure>
        </section>
        <section id="settings-authentication" tabIndex={-1} className="aw-card aw-card--pad ad-settings__section" aria-labelledby="settings-auth-title">
          <p className="aw-label">{t('B · Authentication architecture')}</p><h2 id="settings-auth-title">{t('Session and validation flow')}</h2>
          <ol className="ad-flow">{[['Client channels', 'HTTP-only secure web sessions with CSRF protection, plus dedicated native mobile authentication.'],
            ['Session validation', 'Every API request validates the active session and role claims on the server.'],
            ['Expiry policy', 'Idle inactivity expiry and an absolute session lifetime are enforced server-side.']].map(([title, text], index) =>
            <li key={title}><span className="ad-flow__step aw-mono" aria-hidden="true">{index + 1}</span><div><h3>{t(title)}</h3><p className="aw-small">{t(text)}</p></div></li>)}</ol>
        </section>
        <section id="settings-governance" tabIndex={-1} className="aw-card aw-card--pad ad-settings__section" aria-labelledby="settings-gov-title">
          <p className="aw-label">{t('C · Access governance')}</p><h2 id="settings-gov-title">{t('Fixed domain and tenant boundaries')}</h2>
          <div className="aw-split aw-split--7-5"><div><h3>{t('Five fixed domain roles')}</h3><p className="aw-small">{t('System Administrator, Manager, Site Engineer, Procurement Officer and Supplier are defined in code and cannot be created at runtime.')}</p></div>
            <div><h3>{t('Two organization types')}</h3><p className="aw-small">{t('Construction companies and suppliers are isolated tenants; System Administrators operate without an organization.')}</p></div></div>
        </section>
        <section id="settings-readiness" tabIndex={-1} className="aw-card aw-card--pad ad-settings__section" aria-labelledby="settings-ready-title">
          <p className="aw-label">{t('D · Configuration readiness')}</p><h2 id="settings-ready-title">{t('Policy and endpoint status')}</h2>
          <ul className="ad-readiness">{readiness.map(([title, text, state]) => <li key={title}><div><p className="aw-strong">{t(title)}</p><p className="aw-small aw-muted">{t(text)}</p></div>
            <Pill tone={readinessMeta[state][0]}>{t(readinessMeta[state][1])}</Pill></li>)}</ul>
        </section>
      </div>
    </div>
  </div>
}
