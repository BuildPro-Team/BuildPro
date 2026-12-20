import { useCallback, useState } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Eyebrow, Failure, Loading, Pill } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { roleNames } from './adminModel.js'
import { matrixRoles, policyRows, roleProfiles } from './policyMatrix.js'
import { ProposedTag } from './AdminKit.jsx'

const cellMeta = { allowed: ['checkCircle', 'Allowed (scoped)'], own: ['person', 'Own or assigned'], read: ['visibility', 'Read-only'], none: ['close', 'Not granted'], proposed: ['schedule', 'Proposed'] }
const shortRole = { SYSTEM_ADMINISTRATOR: 'Sys Admin', MANAGER: 'Manager', SITE_ENGINEER: 'Site Eng.', PROCUREMENT_OFFICER: 'Procurement', SUPPLIER: 'Supplier' }

/** AD-06 · Roles & Permissions. Read-only explorer; roles and permissions are fixed in code and server-enforced. */
export function RolesPermissions({ source }) {
  const [role, setRole] = useState('MANAGER')
  const profile = roleProfiles[role]
  const load = useCallback(signal => source.dashboard(signal), [source])
  const counts = useProjectRead(load)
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
        {counts.status === 'loading' ? <Loading label={t('assigned accounts')} />
          : counts.status === 'error' ? <Failure error={counts.error} onRetry={counts.reload} />
          : <p className="aw-figure-sm"><span className="aw-mono">{formatNumber(counts.data.roleAssignments[role])}</span> <span className="aw-small aw-muted">{t('assigned accounts')}</span></p>}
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

export function SystemSettings({ source }) {
  const load = useCallback(signal => source.settings(signal), [source])
  const settings = useProjectRead(load)
  const duration = seconds => t('{count} min', { count: formatNumber(seconds / 60) })
  return <div className="aw-page">
    <section className="aw-banner aw-banner--plain">
      <div className="aw-banner__text"><h1 tabIndex={-1}>{t("System Settings")}</h1>
        <p className="aw-lede">{t("Session settings are managed by the platform operator.")}</p></div>
    </section>
    {settings.status === 'loading' ? <Loading label={t('session settings')} />
      : settings.status === 'error' ? <Failure error={settings.error} onRetry={settings.reload} />
      : <section className="aw-card aw-card--pad" aria-labelledby="session-settings-title">
        <h2 id="session-settings-title">{t("Session expiry")}</h2>
        <dl className="aw-facts">
          <div className="aw-kv"><dt>{t("Idle timeout")}</dt><dd>{duration(settings.data.idleTimeoutSeconds)}</dd></div>
          <div className="aw-kv"><dt>{t("Maximum session lifetime")}</dt><dd>{duration(settings.data.absoluteLifetimeSeconds)}</dd></div>
        </dl>
      </section>}
  </div>
}
