import { useCallback, useEffect, useId, useMemo, useState } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Dialog, Drawer, Empty, Eyebrow, Failure, Loading, Notice, Pager, ShortId } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { accountStatuses, businessRoles, eligibleRoles, lifecycleSafeguards, platformRole, roleNames, statusNames } from './adminModel.js'
import { adminPageSizes } from './adminApi.js'
import { AccountStatus, IdentityKind, IntegrationRequired, RoleBadges } from './AdminKit.jsx'
import { followAdminLink, useOrganizationOptions } from './adminHelpers.js'

const dateOnly = value => value?.slice(0, 10)
const searchDelay = 300

/** AD-02 · User Management. Server-side search, filters and pagination; business accounts are created through the Admin API. */
export function UserManagement({ source, link }) {
  const [query, setQuery] = useState({ status: 'ALL', search: '', organizationId: 'ALL', role: 'ALL', page: 1 })
  const [term, setTerm] = useState(''); const [selected, setSelected] = useState(null); const [provisioning, setProvisioning] = useState(false)
  const ids = useId()
  const change = useCallback(patch => setQuery(value => ({ ...value, ...patch, page: patch.page ?? 1 })), [])
  useEffect(() => {
    const timer = setTimeout(() => setQuery(value => value.search === term.trim() ? value : { ...value, search: term.trim(), page: 1 }), searchDelay)
    return () => clearTimeout(timer)
  }, [term])
  const load = useCallback(signal => source.users({ ...query, pageSize: adminPageSizes.users }, signal), [source, query])
  const read = useProjectRead(load)
  const loadCounts = useCallback(signal => source.dashboard(signal), [source])
  const countsRead = useProjectRead(loadCounts)
  const counts = countsRead.data
  const organizations = useOrganizationOptions(source)
  const [created, setCreated] = useState(null)
  const rows = useMemo(() => read.data?.data ?? [], [read.data])
  const inspected = rows.find(user => user.userId === selected) ?? null
  const page = read.data?.page
  const from = page && page.totalItems ? (page.number - 1) * page.size + 1 : 0
  const to = page ? Math.min(page.number * page.size, page.totalItems) : 0
  return <div className="aw-page">
    <section className="aw-banner" aria-labelledby="users-title">
      <div className="aw-banner__text"><Eyebrow>{t('Platform & tenant identities')}</Eyebrow><h1 id="users-title" tabIndex={-1}>{t('User Management')}</h1>
        <p className="aw-lede">{t('Directory of platform accounts and business identities across construction companies and supplier organizations.')}</p></div>
      <div className="aw-banner__figure"><button type="button" className="aw-btn aw-btn--primary" onClick={() => { setCreated(null); setProvisioning(true) }}><Symbol name="add" size={18} /><span>{t('Provision User')}</span></button></div>
      <div className="aw-banner__tools">
        <Chips label={t('Account status filter')} value={query.status} onChange={status => change({ status })} options={[
          { value: 'ALL', label: t('All users'), count: counts?.totalAccounts }, ...accountStatuses.map(status => ({ value: status, label: t(statusNames[status]), count: counts?.accountStatuses[status] }))]} />
      </div>
    </section>
    {created && <Notice tone="success" action={<a className="aw-btn aw-btn--secondary" href={link(`users/${created.userId}`)} onClick={followAdminLink}>{t('Open full profile')}</a>}>
      {t('Account {name} was created. Hand over the initial password in person or by phone.', { name: created.fullName })}</Notice>}
    <div className="ad-filters">
      <div className="aw-search aw-search--grow"><label className="sr-only" htmlFor={ids + '-search'}>{t('Search full name or email')}</label><Symbol name="search" size={18} />
        <input id={ids + '-search'} type="search" value={term} maxLength={200} placeholder={t('Search full name or email…')} onChange={event => setTerm(event.target.value)} /></div>
      <div className="aw-field aw-field--inline"><label htmlFor={ids + '-org'}>{t('Organization')}</label>
        <select id={ids + '-org'} value={query.organizationId} onChange={event => change({ organizationId: event.target.value })}>
          <option value="ALL">{t('All organizations & platform')}</option><option value="PLATFORM">{t('Platform accounts (no organization)')}</option>
          {organizations.map(row => <option key={row.organizationId} value={row.organizationId}>{row.name}</option>)}</select></div>
      <div className="aw-field aw-field--inline"><label htmlFor={ids + '-role'}>{t('Role')}</label>
        <select id={ids + '-role'} value={query.role} onChange={event => change({ role: event.target.value })}>
          <option value="ALL">{t('All roles')}</option>{[platformRole, ...businessRoles].map(role => <option key={role} value={role}>{t(roleNames[role])}</option>)}</select></div>
    </div>
    <div className={`ad-directory${inspected ? ' ad-directory--inspecting' : ''}`}>
      <section aria-label={t('User directory')} aria-busy={read.status === 'loading'}>
        {read.status === 'loading' ? <Loading label={t('accounts')} />
          : read.status === 'error' ? <Failure error={read.error} onRetry={read.reload} />
          : rows.length ? <div className="aw-table-wrap"><table className="aw-table">
            <caption className="sr-only">{t('User directory')}</caption>
            <thead><tr><th scope="col">{t('Identity')}</th><th scope="col">{t('Organization')}</th><th scope="col">{t('Roles')}</th><th scope="col">{t('Status')}</th></tr></thead>
            <tbody>{rows.map(user => <tr key={user.userId} aria-selected={user.userId === selected}>
              <td><button type="button" className="ad-identity" onClick={() => setSelected(user.userId)} aria-label={t('Inspect {name}', { name: user.fullName })}>
                <Avatar name={user.fullName} userId={user.userId} tone={user.organization ? 'soft' : 'manager'} size="sm" />
                <span><span className="aw-strong aw-block"><bdi>{user.fullName}</bdi></span><span className="aw-small aw-muted"><bdi>{user.email}</bdi></span></span></button></td>
              <td>{user.organization ? <bdi>{user.organization.name}</bdi> : <IdentityKind user={user} />}</td>
              <td><RoleBadges roles={user.roles} /></td><td><AccountStatus status={user.status} /></td></tr>)}</tbody></table></div>
          : <Empty title={t('No accounts match these filters.')} icon="group" />}
        {read.status === 'ready' && <div className="aw-pager-row"><span className="aw-small aw-muted">{page.totalItems ? t('Showing {from}–{to} of {total}', { from, to, total: page.totalItems }) : ''}</span>
          <Pager page={page} onPage={number => change({ page: number })} label={t('User pagination')} /></div>}
      </section>
      {inspected && <aside className="aw-card aw-card--pad ad-inspector" aria-label={t('Identity inspector')}>
        <header className="ad-inspector__head"><Avatar name={inspected.fullName} userId={inspected.userId} tone={inspected.organization ? 'soft' : 'manager'} size="lg" />
          <div className="aw-grow"><IdentityKind user={inspected} /><h2><bdi>{inspected.fullName}</bdi></h2></div>
          <button type="button" className="aw-icon-btn" onClick={() => setSelected(null)} aria-label={t('Close inspector')}><Symbol name="close" size={16} /></button></header>
        <dl className="aw-facts">
          <div className="aw-kv"><dt>{t('Email address')}</dt><dd><bdi>{inspected.email}</bdi></dd></div>
          <div className="aw-kv"><dt>{t('Organization')}</dt><dd>{inspected.organization ? <bdi>{inspected.organization.name}</bdi> : t('Platform account (no organization)')}</dd></div>
          <div className="aw-kv"><dt>{t('Account status')}</dt><dd><AccountStatus status={inspected.status} /></dd></div>
          <div className="aw-kv"><dt>{t('Created')}</dt><dd className="aw-mono"><Day value={dateOnly(inspected.createdAt)} /></dd></div>
        </dl>
        <RoleBadges roles={inspected.roles} />
        <a className="aw-btn aw-btn--primary" href={link(`users/${inspected.userId}`)} onClick={followAdminLink}>{t('Open full profile')}</a>
      </aside>}
    </div>
    {provisioning && <ProvisionDrawer source={source} organizations={organizations} fixedOrganization={null} onClose={() => setProvisioning(false)}
      onCreated={user => { setProvisioning(false); setCreated(user); read.reload(); countsRead.reload() }} />}
  </div>
}

const passwordLength = value => [...value].length

/**
 * Business-account creation with an administrator-entered initial password (approved policy). The server validates and
 * hashes it; the browser keeps it only in this drawer's state, never in storage, and discards it on success or close.
 * Without the live Admin API (the design preview) the form stays a disabled illustration.
 */
export function ProvisionDrawer({ source, organizations, fixedOrganization, onClose, onCreated }) {
  const ids = useId()
  const live = typeof source?.createUser === 'function'
  const choices = live ? organizations.filter(row => row.status === 'ACTIVE') : organizations
  const [organizationId, setOrganizationId] = useState(fixedOrganization?.organizationId ?? (live ? '' : 'PLATFORM'))
  const organization = fixedOrganization ?? organizations.find(row => row.organizationId === organizationId) ?? null
  const [fullName, setFullName] = useState(''); const [email, setEmail] = useState(''); const [roles, setRoles] = useState([])
  const [password, setPassword] = useState(''); const [confirm, setConfirm] = useState('')
  const [pending, setPending] = useState(false); const [error, setError] = useState(null); const [touched, setTouched] = useState(false)
  const eligible = organization ? eligibleRoles(organization).filter(role => role !== platformRole) : []
  const chosen = roles.filter(role => eligible.includes(role))
  const length = passwordLength(password)
  const problems = {
    fullName: !fullName.trim(), email: !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email), organizationId: !organization || organization.status !== 'ACTIVE',
    roles: chosen.length === 0, password: length < 15 || length > 128 || password.trim() !== password, confirm: confirm !== password,
  }
  const ready = live && !pending && !Object.values(problems).some(Boolean)
  const close = () => { setPassword(''); setConfirm(''); onClose() }
  const invalid = field => (touched && problems[field]) || error?.fields?.includes(field) || undefined
  const submit = async event => {
    event.preventDefault(); setTouched(true)
    if (!ready) return
    setPending(true); setError(null)
    try {
      const created = await source.createUser({ fullName: fullName.trim(), email, organizationId: organization.organizationId, roles: chosen, password })
      setPassword(''); setConfirm('')
      onCreated?.(created)
    } catch (failure) { setError(failure); setPassword(''); setConfirm('') } finally { setPending(false) }
  }
  if (!live) return <Drawer kicker={t('Provisioning preview')} title={fixedOrganization ? t('Provision user for {organization}', { organization: fixedOrganization.name }) : t('Create platform user')} onClose={onClose}
    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close')}</button>
      <button type="button" className="aw-btn aw-btn--primary" disabled aria-describedby={ids + '-blocked'}>{t('Provision user')}</button></>}>
    <IntegrationRequired>{t('Account creation needs the live Admin API. No password, token or invitation is generated.')}</IntegrationRequired>
    <p className="sr-only" id={ids + '-blocked'}>{t('Provisioning is unavailable until the backend supports it.')}</p>
    <div className="aw-form">
      <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Full name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" /></div>
      <div className="aw-field"><label htmlFor={ids + '-email'}>{t('Email address')}</label><input id={ids + '-email'} type="email" maxLength={254} autoComplete="off" /></div>
      {!fixedOrganization && <div className="aw-field"><label htmlFor={ids + '-org'}>{t('Organization association')}</label>
        <select id={ids + '-org'} value={organizationId} onChange={event => setOrganizationId(event.target.value)}>
          <option value="PLATFORM">{t('Platform account (no organization)')}</option>
          {organizations.map(row => <option key={row.organizationId} value={row.organizationId}>{row.name}</option>)}</select></div>}
      <fieldset className="ad-eligible"><legend>{t('Eligible roles')}</legend>
        {eligibleRoles(organization).map(role => <label key={role} className="ad-check"><input type="checkbox" disabled /> {t(roleNames[role])}</label>)}
        <p className="aw-small aw-muted">{organization ? t('Roles are limited by the organization type.') : t('Platform accounts can hold only System Administrator.')}</p></fieldset>
    </div>
  </Drawer>
  return <Drawer kicker={t('New business account')} title={fixedOrganization ? t('Provision user for {organization}', { organization: fixedOrganization.name }) : t('Provision business account')}
    onClose={close} busy={pending}
    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={close} disabled={pending}>{t('Close')}</button>
      <button type="submit" form={ids + '-form'} className="aw-btn aw-btn--primary" disabled={pending || (touched && !ready)}>{pending ? t('Saving…') : t('Provision user')}</button></>}>
    <Notice>{t('The account is created active with the initial password you enter. Hand it to its holder in person or by phone, never by email or chat. BuildPro has no self-service password change; the platform operator can replace a password with the provisioning tool.')}</Notice>
    {error && <Notice tone="error">{t(error.message)}</Notice>}
    <form id={ids + '-form'} className="aw-form" onSubmit={submit} noValidate autoComplete="off">
      <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Full name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" required value={fullName}
        disabled={pending} aria-invalid={invalid('fullName')} onChange={event => setFullName(event.target.value)} /></div>
      <div className="aw-field"><label htmlFor={ids + '-email'}>{t('Email address')}</label><input id={ids + '-email'} type="email" maxLength={254} autoComplete="off" required value={email}
        disabled={pending} aria-invalid={invalid('email')} onChange={event => setEmail(event.target.value)} /></div>
      {!fixedOrganization && <div className="aw-field"><label htmlFor={ids + '-org'}>{t('Organization association')}</label>
        <select id={ids + '-org'} value={organizationId} disabled={pending} aria-invalid={invalid('organizationId')} onChange={event => { setOrganizationId(event.target.value); setRoles([]) }}>
          <option value="">{t('Choose an active organization')}</option>
          {choices.map(row => <option key={row.organizationId} value={row.organizationId}>{row.name}</option>)}</select></div>}
      {fixedOrganization && fixedOrganization.status !== 'ACTIVE' && <Notice tone="warning">{t('The organization is inactive. Activate the organization first.')}</Notice>}
      <fieldset className="ad-eligible" aria-invalid={invalid('roles')}><legend>{t('Eligible roles')}</legend>
        {eligible.map(role => <label key={role} className="ad-check"><input type="checkbox" checked={chosen.includes(role)} disabled={pending}
          onChange={() => setRoles(value => value.includes(role) ? value.filter(item => item !== role) : [...value, role])} /> {t(roleNames[role])}</label>)}
        <p className="aw-small aw-muted">{organization ? t('Roles are limited by the organization type.') : t('Choose an organization to see its eligible roles.')}</p></fieldset>
      <div className="aw-field"><label htmlFor={ids + '-password'}>{t('Initial password')}</label>
        <input id={ids + '-password'} type="password" autoComplete="new-password" maxLength={256} value={password} disabled={pending} aria-invalid={invalid('password')}
          aria-describedby={ids + '-rules'} onChange={event => setPassword(event.target.value)} />
        <p className="aw-small aw-muted" id={ids + '-rules'}>{t('15–128 characters, no leading or trailing spaces, not a common value and different from the name and email.')}</p></div>
      <div className="aw-field"><label htmlFor={ids + '-confirm'}>{t('Confirm initial password')}</label>
        <input id={ids + '-confirm'} type="password" autoComplete="new-password" maxLength={256} value={confirm} disabled={pending} aria-invalid={invalid('confirm')}
          onChange={event => setConfirm(event.target.value)} />
        {touched && problems.confirm && <p className="aw-field-error" role="alert">{t('The two passwords do not match.')}</p>}</div>
    </form>
  </Drawer>
}

/** AD-03 · User Details & Access. An unknown identifier renders a not-found state, never another account. */
export function UserDetails({ source, userId, viewerId, link }) {
  const [rolesOpen, setRolesOpen] = useState(false); const [proposed, setProposed] = useState(null); const [done, setDone] = useState(null)
  const load = useCallback(signal => source.user(userId, signal), [source, userId])
  const read = useProjectRead(load)
  const loadCounts = useCallback(signal => source.dashboard(signal), [source])
  const countsRead = useProjectRead(loadCounts)
  const counts = countsRead.data
  const back = <a className="aw-text-link aw-back" href={link('users')} onClick={followAdminLink}><Symbol name="arrowBack" size={16} /><span>{t('User Management')}</span></a>
  if (read.status === 'loading') return <div className="aw-page">{back}<h1 className="sr-only" tabIndex={-1}>{t('User details')}</h1><Loading label={t('account')} /></div>
  if (read.status === 'error') return <div className="aw-page">{read.error?.status === 404
    ? <><Empty title={t('Account not found')} message={t('No account matches this identifier. It may not exist or may be outside the directory.')} icon="person">
      <a className="aw-btn aw-btn--secondary" href={link('users')} onClick={followAdminLink}>{t('Back to User Management')}</a></Empty><h1 className="sr-only" tabIndex={-1}>{t('Account not found')}</h1></>
    : <>{back}<h1 tabIndex={-1}>{t('User details')}</h1><Failure error={read.error} onRetry={read.reload} /></>}</div>
  const user = read.data
  const organization = user.organization
  const eligible = eligibleRoles(organization)
  const guards = lifecycleSafeguards(user, counts?.activeAdministrators, viewerId)
  const transitions = accountStatuses.filter(status => status !== user.status)
  const live = typeof source.setUserStatus === 'function' && typeof source.setUserRoles === 'function'
  const platformAccount = !organization || user.roles.includes(platformRole)
  const editable = live && !platformAccount
  const confirmed = (updated, message) => { read.replace(updated); countsRead.reload(); setDone(message) }
  return <div className="aw-page">
    {back}
    <section className="ad-profile" aria-labelledby="profile-title">
      <Avatar name={user.fullName} userId={user.userId} tone={organization ? 'soft' : 'manager'} size="xxl" />
      <div className="aw-grow">
        <p className="aw-meta-row"><IdentityKind user={user} /><AccountStatus status={user.status} /></p>
        <h1 id="profile-title" tabIndex={-1}><bdi>{user.fullName}</bdi></h1>
        <p className="aw-meta-row aw-small"><bdi>{user.email}</bdi><span>·</span><span>{t('Created')} <Day value={dateOnly(user.createdAt)} /></span><ShortId value={user.userId} /></p>
        <p className="aw-small">{organization ? <>{t('Organization')}: <a className="aw-text-link" href={link(`organizations/${organization.organizationId}`)} onClick={followAdminLink}><bdi>{organization.name}</bdi></a></> : t('Platform account (no organization)')}</p>
      </div>
    </section>
    {done && <Notice tone="success" action={<button type="button" className="aw-icon-btn" onClick={() => setDone(null)} aria-label={t('Dismiss')}><Symbol name="close" size={16} /></button>}>{t(done)}</Notice>}
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="roles-title">
        <header className="aw-card__header"><div><h2 id="roles-title">{t('Assigned roles')}</h2><p className="aw-small aw-muted">{t('Fixed domain roles that the server uses for access checks.')}</p></div>
          <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setDone(null); setRolesOpen(true) }}><Symbol name="edit" size={16} /><span>{t('Manage roles')}</span></button></header>
        <ul className="ad-role-cards">{[platformRole, ...businessRoles].map(role => {
          const assigned = user.roles.includes(role); const allowed = eligible.includes(role)
          return <li key={role} className={`ad-role-card${assigned ? ' is-assigned' : ''}${allowed ? '' : ' is-ineligible'}`}>
            <span className="aw-strong">{t(roleNames[role])}</span>
            <span className="aw-small">{assigned ? t('Assigned') : allowed ? t('Eligible, not assigned') : t('Not eligible for this account type')}</span></li>
        })}</ul>
        <Notice>{live ? t('Server-enforced safeguards: platform accounts keep System Administrator and cannot be changed here; role eligibility follows the organization type.')
          : t('Proposed server safeguards: platform accounts keep System Administrator; role eligibility follows the organization type. These checks must be enforced by the backend.')}</Notice>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="lifecycle-title">
        <p className="aw-label">{t('Security-sensitive operations')}</p><h2 id="lifecycle-title">{t('Account lifecycle controls')}</h2>
        <p className="aw-small aw-muted">{live ? t('Status changes are confirmed, validated by the server and sign the account out of every active session. Reactivation never restores old sessions.')
          : t('Status changes would require confirmation, server-side validation and session revocation. They are unavailable until Admin lifecycle APIs exist.')}</p>
        {guards.self && <Notice tone="warning">{live ? t('Enforced safeguard: administrators cannot change their own account status (self-lockout prevention).')
          : t('Proposed safeguard: administrators cannot change their own account status (self-lockout prevention).')}</Notice>}
        {guards.lastActiveAdmin && <Notice tone="warning">{live ? t('Enforced safeguard: the last active System Administrator cannot be deactivated or suspended.')
          : t('Proposed safeguard: the last active System Administrator cannot be deactivated or suspended.')}</Notice>}
        {live && platformAccount && <Notice tone="warning">{t('Platform administrator accounts are managed only with the operator bootstrap tool.')}</Notice>}
        <div className="aw-actions">{transitions.map(status => <button key={status} type="button" className={`aw-btn ${status === 'SUSPENDED' ? 'aw-btn--danger-outline' : 'aw-btn--secondary'}`}
          disabled={live && platformAccount} onClick={() => { setDone(null); setProposed(status) }}>{status === 'ACTIVE' ? t('Activate account') : status === 'INACTIVE' ? t('Deactivate account') : t('Suspend account')}</button>)}</div>
      </section>
    </div>
    {rolesOpen && <RolesDrawer user={user} eligible={eligible} editable={editable && user.status === 'ACTIVE' && organization?.status === 'ACTIVE'} live={live}
      source={source} onClose={() => setRolesOpen(false)} onReload={read.reload}
      onSaved={updated => { setRolesOpen(false); confirmed(updated, 'Roles updated. The account was signed out of its active sessions.') }} />}
    {proposed && <StatusDialog user={user} proposed={proposed} editable={editable} source={source} onClose={() => setProposed(null)} onReload={read.reload}
      onSaved={updated => { setProposed(null); confirmed(updated, 'Account status changed. The account was signed out of its active sessions.') }} />}
  </div>
}

/** Confirmed role replacement. Only the organization type's business roles can be chosen; the server re-validates. */
function RolesDrawer({ user, eligible, editable, live, source, onClose, onSaved, onReload }) {
  const [selected, setSelected] = useState(() => user.roles.filter(role => eligible.includes(role) && role !== platformRole))
  const [pending, setPending] = useState(false); const [error, setError] = useState(null)
  const changed = selected.length > 0 && (selected.length !== user.roles.length || selected.some(role => !user.roles.includes(role)))
  const toggle = role => setSelected(value => value.includes(role) ? value.filter(item => item !== role) : [...value, role])
  const submit = async () => {
    if (pending || !changed) return
    setPending(true); setError(null)
    try { onSaved(await source.setUserRoles(user.userId, user.revision, selected)) } catch (failure) { setError(failure) } finally { setPending(false) }
  }
  return <Drawer kicker={t('Eligible roles for this account type')} title={t('Manage role assignments')} onClose={onClose} busy={pending}
    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={pending}>{t('Close')}</button>
      <button type="button" className="aw-btn aw-btn--primary" disabled={!editable || !changed || pending} onClick={submit}>{pending ? t('Saving…') : t('Update roles')}</button></>}>
    {!live ? <IntegrationRequired /> : !editable && <Notice tone="warning">{user.roles.includes(platformRole) || !user.organization
      ? t('Platform administrator accounts are managed only with the operator bootstrap tool.')
      : t('Roles can be changed only for active accounts in active organizations.')}</Notice>}
    {error && <Notice tone="error" action={error.status === 412 ? <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { onClose(); onReload() }}>{t('Reload latest')}</button> : null}>{t(error.message)}</Notice>}
    <fieldset className="ad-eligible" aria-invalid={error?.fields?.includes('roles') || undefined}><legend>{t('Roles')}</legend>{[platformRole, ...businessRoles].map(role => <label key={role} className="ad-check">
      <input type="checkbox" checked={editable ? selected.includes(role) : user.roles.includes(role)} disabled={!editable || pending || !eligible.includes(role) || role === platformRole}
        onChange={() => toggle(role)} /> {t(roleNames[role])}
      {!eligible.includes(role) && <span className="aw-small aw-muted"> — {t('Not eligible for this account type')}</span>}</label>)}</fieldset>
    {editable && <p className="aw-small aw-muted">{t('Saving replaces the account’s roles and signs it out of every active session.')}</p>}
  </Drawer>
}

/** Confirmed lifecycle change; disabled for platform accounts and for the read-only preview. */
function StatusDialog({ user, proposed, editable, source, onClose, onSaved, onReload }) {
  const [pending, setPending] = useState(false); const [error, setError] = useState(null)
  const submit = async () => {
    if (pending) return
    setPending(true); setError(null)
    try { onSaved(await source.setUserStatus(user.userId, user.revision, proposed)) } catch (failure) { setError(failure) } finally { setPending(false) }
  }
  return <Dialog title={t('Confirm account status change')} onCancel={onClose} busy={pending} actions={<>
    <button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={pending}>{t('Close')}</button>
    <button type="button" className={`aw-btn ${proposed === 'SUSPENDED' ? 'aw-btn--danger' : 'aw-btn--primary'}`} disabled={!editable || pending} onClick={submit}>{pending ? t('Saving…') : t('Change status')}</button></>}>
    <dl className="aw-facts"><div className="aw-kv"><dt>{t('Account')}</dt><dd><bdi>{user.fullName}</bdi></dd></div>
      <div className="aw-kv"><dt>{t('Current status')}</dt><dd><AccountStatus status={user.status} /></dd></div>
      <div className="aw-kv"><dt>{t('Proposed status')}</dt><dd><AccountStatus status={proposed} /></dd></div></dl>
    {editable ? <p className="aw-small">{t('The account will be signed out of every active session. Roles, project memberships and records are kept.')}</p>
      : <IntegrationRequired>{t('No status change is made. A future Admin lifecycle API must validate the change, enforce the safeguards and revoke affected sessions.')}</IntegrationRequired>}
    {error && <Notice tone="error" action={error.status === 412 ? <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { onClose(); onReload() }}>{t('Reload latest')}</button> : null}>{t(error.message)}</Notice>}
  </Dialog>
}
