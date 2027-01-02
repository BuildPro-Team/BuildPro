import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useId, useState } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Dialog, Drawer, Empty, Eyebrow, Failure, Loading, Notice, Pager, Pill, Segmented, ShortId } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { businessRoles, organizationTypes, platformRole, roleNames, typeNames } from './adminModel.js'
import { adminPageSizes } from './adminApi.js'
import { AccountStatus, IntegrationRequired, OrgType, OrganizationVisual, RoleBadges } from './AdminKit.jsx'
import { followAdminLink } from './adminHelpers.js'
import { ProvisionDrawer } from './AdminUsers.jsx'

const dateOnly = value => value?.slice(0, 10)
const OrgStatus = ({ status }) => <Pill tone={status === 'ACTIVE' ? 'success' : 'neutral'}>{status === 'ACTIVE' ? t('Active') : t('Inactive')}</Pill>

/** AD-04 · Organization Management. Server-side type filter and pagination; creation needs the live Admin API. */
export function OrganizationManagement({ source, link }) {
  const [query, setQuery] = useState({ type: 'ALL', page: 1 }); const [view, setView] = useState('GRID'); const [creating, setCreating] = useState(false)
  const load = useCallback(signal => source.organizations({ ...query, pageSize: adminPageSizes.organizations }, signal), [source, query])
  const read = useProjectRead(load)
  const loadCounts = useCallback(signal => source.dashboard(signal), [source])
  const countsRead = useProjectRead(loadCounts)
  const counts = countsRead.data
  const [created, setCreated] = useState(null)
  const visible = read.data?.data ?? []
  return <div className="aw-page">
    <section className="aw-banner" aria-labelledby="orgs-title">
      <div className="aw-banner__text"><Eyebrow>{t('Registered platform tenants')}</Eyebrow><h1 id="orgs-title" tabIndex={-1}>{t('Organization Management')}</h1>
        <p className="aw-lede">{t('Directory of construction companies and supplier organizations. Photographs are illustrative and do not show the registered companies.')}</p></div>
      <div className="aw-banner__figure"><button type="button" className="aw-btn aw-btn--primary" onClick={() => { setCreated(null); setCreating(true) }}><Symbol name="add" size={18} /><span>{t('Create Organization')}</span></button></div>
      <div className="aw-banner__tools">
        <Chips label={t('Filter by organization type')} value={query.type} onChange={type => setQuery({ type, page: 1 })} options={[{ value: 'ALL', label: t('All'), count: counts?.totalOrganizations },
          { value: 'CONSTRUCTION_COMPANY', label: t('Construction'), count: counts?.organizationTypes.CONSTRUCTION_COMPANY }, { value: 'SUPPLIER', label: t('Suppliers'), count: counts?.organizationTypes.SUPPLIER }]} />
        <Segmented label={t('Organization view')} value={view} onChange={setView} options={[{ value: 'GRID', label: t('Gallery'), icon: 'gridView' }, { value: 'LIST', label: t('List'), icon: 'viewList' }]} />
      </div>
    </section>
    {created && <Notice tone="success" action={<a className="aw-btn aw-btn--secondary" href={link(`organizations/${created.organizationId}`)} onClick={followAdminLink}>{t('Open organization')}</a>}>
      {t('Organization {name} was created.', { name: created.name })}</Notice>}
    {read.status === 'loading' ? <Loading label={t('organizations')} />
      : read.status === 'error' ? <Failure error={read.error} onRetry={read.reload} />
      : !visible.length ? <Empty title={t('No organizations match this filter.')} icon="apartment" />
      : view === 'GRID' ? <ul className="ad-gallery" aria-label={t('Organizations')}>{visible.map((row, index) => <li key={row.organizationId} className="aw-card ad-org">
        <OrganizationVisual organization={row} className="ad-org__cover" priority={index < 2} sizes="(max-width: 820px) 100vw, 33vw" />
        <div className="aw-card--pad ad-org__body">
          <p className="aw-meta-row"><OrgType type={row.type} /><OrgStatus status={row.status} /></p>
          <h2><a className="ad-org__link" href={link(`organizations/${row.organizationId}`)} onClick={followAdminLink}><bdi>{row.name}</bdi></a></h2>
          <p className="aw-small aw-muted">{t('{count} member accounts', { count: formatNumber(row.memberCount) })} · {t('Registered')} <Day value={dateOnly(row.createdAt)} /></p>
        </div></li>)}</ul>
      : <div className="aw-table-wrap"><table className="aw-table"><caption className="sr-only">{t('Organizations')}</caption>
        <thead><tr><th scope="col">{t('Organization')}</th><th scope="col">{t('Type')}</th><th scope="col">{t('Status')}</th><th scope="col" className="aw-end">{t('Members')}</th></tr></thead>
        <tbody>{visible.map(row => <tr key={row.organizationId}><td><a className="aw-text-link" href={link(`organizations/${row.organizationId}`)} onClick={followAdminLink}><bdi>{row.name}</bdi></a></td>
          <td><OrgType type={row.type} /></td><td><OrgStatus status={row.status} /></td><td className="aw-end aw-mono">{formatNumber(row.memberCount)}</td></tr>)}</tbody></table></div>}
    {read.status === 'ready' && <Pager page={read.data.page} onPage={page => setQuery(value => ({ ...value, page }))} label={t('Organization pagination')} />}
    {creating && <CreateOrganizationDrawer source={source} onClose={() => setCreating(false)}
      onCreated={organization => { setCreating(false); setCreated(organization); read.reload(); countsRead.reload() }} />}
  </div>
}

/** Organization registration. Enabled only with the live Admin API; the server validates type and duplicate names. */
function CreateOrganizationDrawer({ source, onClose, onCreated }) {
  const ids = useId()
  const live = typeof source.createOrganization === 'function'
  const [name, setName] = useState(''); const [type, setType] = useState(organizationTypes[0])
  const [pending, setPending] = useState(false); const [error, setError] = useState(null)
  const ready = live && name.trim().length > 0 && !pending
  const submit = async event => {
    event.preventDefault()
    if (!ready) return
    setPending(true); setError(null)
    try { onCreated(await source.createOrganization(name.trim(), type)) } catch (failure) { setError(failure) } finally { setPending(false) }
  }
  return <Drawer kicker={live ? t('New tenant') : t('Organization preview')} title={t('Create Organization')} onClose={onClose} busy={pending}
    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={pending}>{t('Close')}</button>
      <button type="submit" form={ids + '-form'} className="aw-btn aw-btn--primary" disabled={!ready}>{pending ? t('Saving…') : t('Create Organization')}</button></>}>
    {live ? <p className="aw-small aw-muted">{t('The organization is created as active. Member accounts are provisioned separately.')}</p> : <IntegrationRequired />}
    {error && <Notice tone="error">{t(error.message)}</Notice>}
    <form id={ids + '-form'} className="aw-form" onSubmit={submit} noValidate>
      <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Organization name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" required value={name}
        disabled={!live || pending} aria-invalid={error?.fields?.includes('name') || undefined} onChange={event => setName(event.target.value)} /></div>
      <div className="aw-field"><label htmlFor={ids + '-type'}>{t('Organization type')}</label><select id={ids + '-type'} value={type} disabled={!live || pending}
        aria-invalid={error?.fields?.includes('type') || undefined} onChange={event => setType(event.target.value)}>{organizationTypes.map(key => <option key={key} value={key}>{t(typeNames[key])}</option>)}</select></div>
    </form>
  </Drawer>
}

/** AD-05 · Organization Workspace. Identity metadata only; platform administration stops at the tenant boundary. */
export function OrganizationWorkspace({ source, organizationId, link }) {
  const [provisioning, setProvisioning] = useState(false); const [statusChange, setStatusChange] = useState(false)
  const [pending, setPending] = useState(false); const [failure, setFailure] = useState(null); const [done, setDone] = useState(null)
  const load = useCallback(signal => source.organization(organizationId, signal), [source, organizationId])
  const read = useProjectRead(load)
  const back = <a className="aw-text-link aw-back" href={link('organizations')} onClick={followAdminLink}><Symbol name="arrowBack" size={16} /><span>{t('Organizations')}</span></a>
  if (read.status === 'loading') return <div className="aw-page">{back}<h1 className="sr-only" tabIndex={-1}>{t('Organization workspace')}</h1><Loading label={t('organization')} /></div>
  if (read.status === 'error') return <div className="aw-page">{read.error?.status === 404
    ? <><Empty title={t('Organization not found')} message={t('No organization matches this identifier.')} icon="apartment">
      <a className="aw-btn aw-btn--secondary" href={link('organizations')} onClick={followAdminLink}>{t('Back to Organization Management')}</a></Empty><h1 className="sr-only" tabIndex={-1}>{t('Organization not found')}</h1></>
    : <>{back}<h1 tabIndex={-1}>{t('Organization workspace')}</h1><Failure error={read.error} onRetry={read.reload} /></>}</div>
  const { organization, members, roleAssignments, revision } = read.data
  const live = typeof source.setOrganizationStatus === 'function'
  const nextStatus = organization.status === 'ACTIVE' ? 'INACTIVE' : 'ACTIVE'
  const changeStatus = async () => {
    if (pending || !live) return
    setPending(true); setFailure(null)
    try {
      await source.setOrganizationStatus(organization.organizationId, revision, nextStatus)
      setStatusChange(false); setDone(nextStatus === 'ACTIVE' ? 'Organization activated. Its members can sign in again.' : 'Organization deactivated. Its members were signed out; accounts and records are kept.')
      read.reload()
    } catch (error) { setFailure(error) } finally { setPending(false) }
  }
  const roles = [platformRole, ...businessRoles].map(role => [role, roleAssignments[role]]).filter(([, count]) => count > 0)
  return <div className="aw-page">
    {back}
    <section className="ad-org-cover" aria-labelledby="org-title">
      <OrganizationVisual organization={organization} className="ad-org-cover__media" priority sizes="100vw" />
      <div className="ad-org-cover__identity">
        <p className="aw-meta-row"><OrgType type={organization.type} /><OrgStatus status={organization.status} /><ShortId value={organization.organizationId} /></p>
        <RecordImage kind="organizations" id={organization.organizationId} className="bp-record-mark" alt={t('Organization logo')} />
        <h1 id="org-title" tabIndex={-1}><bdi>{organization.name}</bdi></h1>
        <div className="aw-actions">
          <button type="button" className="aw-btn aw-btn--accent" onClick={() => setProvisioning(true)}><Symbol name="add" size={16} /><span>{t('Provision User')}</span></button>
          <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setDone(null); setFailure(null); setStatusChange(true) }}>{organization.status === 'ACTIVE' ? t('Deactivate organization') : t('Activate organization')}</button>
        </div>
      </div>
    </section>
    <RecordImage kind="organizations" id={organization.organizationId} edit hidePicture />
    {done && <Notice tone="success">{t(done)}</Notice>}
    <dl className="ad-metrics">
      <div><dt>{t('Registered')}</dt><dd className="aw-mono"><Day value={dateOnly(organization.createdAt)} /></dd></div>
      <div><dt>{t('Member accounts')}</dt><dd className="aw-mono">{formatNumber(organization.memberCount)}</dd></div>
      <div><dt>{t('Active accounts')}</dt><dd className="aw-mono">{t('{active} of {total}', { active: formatNumber(organization.activeMemberCount), total: formatNumber(organization.memberCount) })}</dd></div>
    </dl>
    <div className="aw-split aw-split--8-4">
      <section className="aw-card aw-card--pad" aria-labelledby="members-title">
        <h2 id="members-title">{t('Organization members')}</h2>
        {members.length < organization.memberCount && <Notice>{t('Showing the first {count} members by name. Use User Management to search all members.', { count: formatNumber(members.length) })}</Notice>}
        {members.length ? <ul className="aw-list" aria-label={t('Organization members')}>{members.map(user => <li key={user.userId} className="aw-list-row">
          <Avatar name={user.fullName} userId={user.userId} size="sm" />
          <a className="aw-grow aw-text-link" href={link(`users/${user.userId}`)} onClick={followAdminLink}><bdi>{user.fullName}</bdi></a>
          <RoleBadges roles={user.roles} /><AccountStatus status={user.status} /></li>)}</ul> : <Empty title={t('No member accounts yet.')} icon="group" />}
      </section>
      <aside className="aw-card aw-card--pad" aria-labelledby="distribution-title">
        <h2 id="distribution-title">{t('Role distribution')}</h2>
        <p className="aw-small aw-muted">{t('People may hold several roles; counts are role assignments.')}</p>
        {roles.length ? <ul className="ad-roles">{roles.map(([role, value]) => <li key={role}><span>{t(roleNames[role])}</span><span className="aw-mono">{formatNumber(value)}</span></li>)}</ul> : <p className="aw-muted">{t('No roles assigned.')}</p>}
        <div className="ad-boundary"><Symbol name="lock" size={18} /><div><p className="aw-strong">{t('Tenant isolation boundary')}</p>
          <p className="aw-small">{t('Platform administrators manage registration, status and member accounts only. Projects, tasks, material requests, RFQs, quotations, purchase orders, deliveries and conversations stay inside the tenant.')}</p></div></div>
      </aside>
    </div>
    {provisioning && <ProvisionDrawer source={source} organizations={[]} fixedOrganization={organization} onClose={() => setProvisioning(false)}
      onCreated={() => { setProvisioning(false); setDone('Account created. Hand over the initial password in person or by phone.'); read.reload() }} />}
    {statusChange && <Dialog title={t('Change organization status?')} onCancel={() => setStatusChange(false)} busy={pending} actions={<>
      <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setStatusChange(false)} disabled={pending}>{t('Close')}</button>
      <button type="button" className={`aw-btn ${nextStatus === 'INACTIVE' ? 'aw-btn--danger' : 'aw-btn--primary'}`} disabled={!live || pending} onClick={changeStatus}>{pending ? t('Saving…') : t('Change status')}</button></>}>
      <p className="aw-strong"><bdi>{organization.name}</bdi></p>
      <p>{t('Organization status controls tenant-level access. Individual account statuses would not be changed silently.')}</p>
      {live ? <p className="aw-small">{nextStatus === 'INACTIVE'
        ? t('Deactivation signs every member out and blocks sign-in until the organization is activated again. Accounts, roles, projects and records are kept.')
        : t('Activation lets members with active accounts sign in again. Previously ended sessions are not restored.')}</p> : <IntegrationRequired />}
      {failure && <Notice tone="error" action={failure.status === 412 ? <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setStatusChange(false); read.reload() }}>{t('Reload latest')}</button> : null}>{t(failure.message)}</Notice>}
    </Dialog>}
  </div>
}
