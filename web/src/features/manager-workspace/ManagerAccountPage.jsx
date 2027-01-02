import { RecordImage } from '../../components/RecordImage.jsx'
import { useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { usePageTrail } from '../../layouts/pageChromeContext.js'
import { t } from '../../i18n/i18n.js'
import { Avatar, Instant, Notice, Pill } from './ManagerKit.jsx'

const roleNames = { MANAGER: 'Manager', SITE_ENGINEER: 'Site Engineer', PROCUREMENT_OFFICER: 'Procurement Officer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }
const access = [
  ['group', 'Project & Team Administration', '/projects'],
  ['taskAlt', 'Material Request Decisions', '/projects'],
  ['visibility', 'RFQ & Purchase Order Read-only Oversight', '/purchase-orders'],
  ['localShipping', 'Delivery & Fulfillment Monitoring', '/deliveries'],
]

/**
 * ARCH-08 · Architectural Account. Shows only the authenticated identity and the session expiry instants the
 * server returns; tokens, cookies and credentials are never available to JavaScript and are never shown.
 */
export function ManagerAccountPage({ auth }) {
  const { user, session } = auth.current
  const [check, setCheck] = useState('idle'); const [copied, setCopied] = useState(null); const [checkedAt, setCheckedAt] = useState(() => Date.now())
  usePageTrail([{ label: t('Architectural Personal Workspace') }])
  async function runCheck() {
    setCheck('checking')
    try { await auth.retry(); setCheck('done') } catch { setCheck('failed') }
    setCheckedAt(Date.now())
  }
  async function copy(label, value) {
    try { await navigator.clipboard.writeText(value); setCopied(label) } catch { setCopied('failed') }
  }
  const expired = Date.parse(session.absoluteExpiresAtUtc) <= checkedAt
  const state = check === 'checking' ? ['neutral', 'Checking…'] : auth.error || check === 'failed' ? ['error', 'Check failed'] : expired ? ['warning', 'Session expired'] : ['success', 'Valid session']
  return <div className="aw-page">
    <section className="aw-cover" aria-labelledby="account-title">
      <ArchitecturalImage name="harborBridge" priority decorative sizes="(max-width: 1024px) 100vw, 1368px" className="aw-cover__image" />
      <div className="aw-cover__shade" aria-hidden="true" />
      <span className="aw-cover__tag">{t('Organization account · Illustrative cover')}</span>
      <div className="aw-cover__identity">
        <Avatar name={user.fullName} userId={user.id} tone="manager" size="xxl" />
        <div className="aw-cover__text">
          <h1 id="account-title" tabIndex={-1}><bdi>{user.fullName}</bdi></h1>
          <ul className="aw-badges" aria-label={t('Assigned roles')}>{user.roles.map(role => <li key={role}><Pill tone="accent" mono>{t(roleNames[role] ?? 'Assigned role')}</Pill></li>)}</ul>
          <div className="aw-cover__ids">
            <button type="button" className="aw-copy" onClick={() => copy('user', user.id)} aria-label={t('Copy user identifier')}>
              <span className="aw-mono">{t('User ID')}: {user.id}</span></button>
            {user.organizationId && <button type="button" className="aw-copy" onClick={() => copy('organization', user.organizationId)} aria-label={t('Copy organization identifier')}>
              <span className="aw-mono">{t('Organization ID')}: {user.organizationId}</span></button>}
          </div>
          <p className="sr-only" role="status">{copied === 'failed' ? t('Copy is unavailable in this browser.') : copied ? t('Identifier copied.') : ''}</p>
        </div>
        <button type="button" className="aw-btn aw-btn--accent" onClick={runCheck} disabled={check === 'checking'}><Symbol name="checkCircle" size={18} /><span>{t('Check Session')}</span></button>
      </div>
    </section>
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="access-title">
        <RecordImage kind="avatars" id={user.id} edit hidePicture />
        <RecordImage kind="organizations" id={user.organizationId} className="bp-record-mark" alt={t('Organization logo')} />
        <h2 id="access-title">{t('Role-Based Workspace Access')}</h2>
        <p className="aw-muted">{user.organizationId ? t('Authenticated with the Manager role within your organization. The server enforces every permission.') : t('This account has no organization membership, so organization workspaces are unavailable.')}</p>
        <ul className="aw-access">{access.map(([icon, label, href]) => <li key={label}>
          <a href={href} onClick={followLink} className="aw-access__item"><span className="aw-access__icon" aria-hidden="true"><Symbol name={icon} size={20} /></span><span>{t(label)}</span><Symbol name="arrowForward" size={16} /></a>
        </li>)}</ul>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="session-title" aria-busy={check === 'checking'}>
        <header className="aw-card__header"><h2 id="session-title">{t('Session Information')}</h2><Pill tone={state[0]}>{t(state[1])}</Pill></header>
        {auth.error || check === 'failed' ? <Notice tone="error">{t('Unable to verify session status. Retry Check Session.')}</Notice>
          : expired ? <Notice tone="warning">{t('Your session has expired. Sign in again to continue.')}</Notice>
          : <dl className="aw-facts">
            <div className="aw-kv"><dt>{t('Absolute expiry')}</dt><dd className="aw-mono"><Instant value={session.absoluteExpiresAtUtc} /></dd></div>
            <div className="aw-kv"><dt>{t('Idle expiry')}</dt><dd className="aw-mono"><Instant value={session.idleExpiresAtUtc} /></dd></div>
          </dl>}
        {check === 'done' && !auth.error && <p className="aw-small aw-muted" role="status">{t('Session rechecked with the server.')}</p>}
        <p className="aw-small aw-muted">{t('Session secrets stay in secure cookies and are never shown here.')}</p>
      </section>
    </div>
  </div>
}
