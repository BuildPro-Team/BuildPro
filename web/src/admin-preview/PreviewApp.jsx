import { useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react'
import '../styles/global.css'
import './preview.css'
import { Symbol } from '../components/Symbol.jsx'
import { LanguageSwitcher } from '../i18n/LanguageSwitcher.jsx'
import { t, useLanguage } from '../i18n/i18n.js'
import { AdminOverview } from '../features/admin-workspace/AdminOverview.jsx'
import { UserDetails, UserManagement } from '../features/admin-workspace/AdminUsers.jsx'
import { OrganizationManagement, OrganizationWorkspace } from '../features/admin-workspace/AdminOrganizations.jsx'
import { RolesPermissions, SystemSettings } from '../features/admin-workspace/AdminGovernance.jsx'
import { SystemMonitoring } from './PreviewMonitoring.jsx'
import { emptyDirectory, previewDirectory, previewTelemetry, previewUsers, previewViewerId } from './fixtures.js'
import { createFixtureSource, unavailableSource } from './fixtureSource.js'

// Local, development-only design preview. It has no authentication context, makes no network requests and grants
// nothing: it renders the Admin screens over a synthetic fixture source shaped like the Admin API. Routing is hash-based.
const subscribe = listener => { window.addEventListener('hashchange', listener); return () => window.removeEventListener('hashchange', listener) }
const useHashPath = () => useSyncExternalStore(subscribe, () => location.hash.replace(/^#\/?/u, '') || 'dashboard')
const link = path => `#/${path}`
const nav = [['dashboard', 'Dashboard', 'dashboard'], ['users', 'Users', 'group'], ['organizations', 'Organizations', 'apartment'],
  ['roles', 'Roles & Permissions', 'visibility'], ['monitoring', 'Monitoring', 'schedule'], ['settings', 'Settings', 'layers']]
const datasets = { sample: 'Illustrative data', empty: 'Empty directory', unavailable: 'Service unavailable' }

export function PreviewApp() {
  useLanguage()
  const path = useHashPath(); const [dataset, setDataset] = useState('sample')
  const main = useRef(null); const first = useRef(true)
  const source = useMemo(() => dataset === 'sample' ? createFixtureSource(previewDirectory) : dataset === 'empty' ? createFixtureSource(emptyDirectory) : unavailableSource, [dataset])
  const telemetry = dataset === 'sample' ? previewTelemetry : null
  const viewer = previewUsers.find(user => user.userId === previewViewerId)
  const [section, id] = path.split('/')
  useEffect(() => { document.title = t('Admin Design Preview — Illustrative Data') })
  useLayoutEffect(() => {
    if (first.current) { first.current = false; return }
    const heading = main.current?.querySelector('h1'); if (heading) { heading.tabIndex = -1; heading.focus() }
  }, [path])
  const screen = section === 'users' ? (id ? <UserDetails key={id} source={source} userId={id} viewerId={previewViewerId} link={link} /> : <UserManagement key={dataset} source={source} link={link} />)
    : section === 'organizations' ? (id ? <OrganizationWorkspace key={id} source={source} organizationId={id} link={link} /> : <OrganizationManagement key={dataset} source={source} link={link} />)
    : section === 'roles' ? <RolesPermissions source={source} />
    : section === 'monitoring' ? <SystemMonitoring telemetry={telemetry} />
    : section === 'settings' ? <SystemSettings source={source} />
    : section === 'dashboard' ? <AdminOverview source={source} viewer={dataset === 'sample' ? viewer : null} link={link} />
    : <section className="aw-page"><h1 tabIndex={-1}>{t('Page unavailable')}</h1><a className="aw-text-link" href={link('dashboard')}>{t('Dashboard')}</a></section>
  return <div className="app-shell app-shell--rail ad-preview">
    <div className="sidebar" role="complementary" aria-label={t('Admin preview navigation')}>
      <div className="brand"><img src="/images/favicon.svg" alt="" width="32" height="32" /><span className="brand__text"><strong>BuildPro</strong><small>{t('Admin preview')}</small></span></div>
      <nav aria-label={t('Admin preview navigation')}><ul className="nav-list">{nav.map(([key, label, icon]) => { const active = section === key
        return <li key={key}><a className={`nav-link${active ? ' nav-link--active' : ''}`} href={link(key)} aria-current={active ? 'page' : undefined} title={t(label)}>
          <Symbol name={icon} filled={active} className="nav-link__icon" /><span className="nav-link__label">{t(label)}</span></a></li> })}</ul></nav>
    </div>
    <div className="shell-content">
      <header className="topbar ad-preview__bar">
        <p className="ad-preview__label" role="status"><Symbol name="warning" size={16} /><strong>{t('Admin Design Preview — Illustrative Data')}</strong></p>
        <div className="topbar__tools">
          <label className="ad-preview__data"><span>{t('Preview data')}</span>
            <select value={dataset} onChange={event => setDataset(event.target.value)}>{Object.entries(datasets).map(([key, label]) => <option key={key} value={key}>{t(label)}</option>)}</select></label>
          <LanguageSwitcher className="topbar__language" />
        </div>
      </header>
      <nav className="ad-preview__mobile" aria-label={t('Admin preview navigation')}><ul>{nav.map(([key, label]) => <li key={key}>
        <a href={link(key)} aria-current={section === key ? 'page' : undefined}>{t(label)}</a></li>)}</ul></nav>
      <main className="main-content" ref={main} tabIndex={-1}>{screen}</main>
    </div>
  </div>
}
