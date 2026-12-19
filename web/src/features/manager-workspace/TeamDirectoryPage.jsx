import { useCallback, useId, useMemo, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { roleLabel } from '../project-management/projectValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Dialog, Drawer, Empty, Failure, Loading, Masthead, Notice, Pager, Pill, ShortId, Vignette } from './ManagerKit.jsx'
import { filterMembers, roleDistribution } from './managerPresentation.js'

const roleTone = { MANAGER: 'accent', SITE_ENGINEER: 'primary', PROCUREMENT_OFFICER: 'info' }
const RoleBadges = ({ roles }) => <ul className="aw-badges" aria-label={t('Organization roles')}>
  {roles.map(role => <li key={role}><Pill tone={roleTone[role]}>{t(roleLabel(role))}</Pill></li>)}</ul>

/** ARCH-01 · Project Team Directory. Membership only; organization roles are never edited here. */
export function TeamDirectoryPage({ api, projectId, currentUserId }) {
  const [role, setRole] = useState('ALL'); const [search, setSearch] = useState('')
  const [page, setPage] = useState(1); const [version, setVersion] = useState(0)
  const [adding, setAdding] = useState(false); const [removal, setRemoval] = useState(null); const [conflict, setConflict] = useState(null)
  const [message, setMessage] = useState(null)
  const searchId = useId()
  const projectRead = useProjectRead(useCallback(signal => api.detail(projectId, signal), [api, projectId]))
  const membersRead = useProjectRead(useCallback(signal => api.members(projectId, { page, pageSize: 100 }, signal), [api, projectId, page]), null, undefined, version)
  const write = useProjectWrite()
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Project Team Directory') }])

  const members = useMemo(() => membersRead.data?.data ?? [], [membersRead.data])
  const counts = useMemo(() => roleDistribution(members), [members])
  const visible = useMemo(() => filterMembers(members, { role, search }), [members, role, search])
  const total = membersRead.data?.page.totalItems ?? 0
  const partial = membersRead.data && membersRead.data.page.totalPages > 1

  function refresh(text) { setMessage(text); setVersion(value => value + 1) }
  async function remove() {
    const member = removal
    const result = await write.run(signal => api.remove(projectId, member, signal))
    if (result.ok) { setRemoval(null); refresh(t('{name} was removed from this Project. Their organization account and roles are unchanged.', { name: member.fullName })) }
    else if (result.error) {
      setRemoval(null)
      if (result.error.code === 'PROJECT_MEMBER_ASSIGNED_TASK') setConflict(member)
      else if ([403, 404].includes(result.error.status)) membersRead.fail(result.error)
      else refresh(null)
    }
  }

  const share = value => members.length ? `${(value / members.length) * 100}%` : '0%'
  return <div className="aw-page">
    <TopbarActions><button type="button" className="aw-btn aw-btn--primary aw-btn--topbar" onClick={() => { setMessage(null); setAdding(true) }}
      disabled={membersRead.status !== 'ready'}><Symbol name="add" size={18} /><span>{t('Add Member')}</span></button></TopbarActions>
    {projectRead.status === 'error' && <Failure error={projectRead.error} onRetry={projectRead.reload} />}
    <Masthead titleId="team-title" eyebrow={<>{t('Authorized Project Roster')} · <ShortId value={projectId} /></>}
      badge={project && <Pill tone={project.status === 'ACTIVE' ? 'primary' : 'neutral'}>{project.status === 'ACTIVE' ? t('Active Project') : t('Completed Project')}</Pill>}
      title={t('Architectural People Directory')}
      lede={project ? t('{name} authorized members. Buyer roles are governed at the organization level; project membership remains editable after completion.', { name: project.name }) : t('Authorized members of this Project.')}
      aside={<Vignette image="skylineTower" tag={t('Role composition')}>
        <p className="aw-vignette__figure"><span className="aw-mono aw-figure">{formatNumber(total)}</span><span>{t('Authorized Members')}</span></p>
        <div className="aw-stack-bar" aria-hidden="true">
          <span className="aw-stack-bar__accent" style={{ inlineSize: share(counts.MANAGER) }} />
          <span className="aw-stack-bar__soft" style={{ inlineSize: share(counts.SITE_ENGINEER) }} />
          <span className="aw-stack-bar__success" style={{ inlineSize: share(counts.PROCUREMENT_OFFICER) }} />
        </div>
        <p className="aw-vignette__caption aw-mono">{t('{managers} Manager · {engineers} Engineers · {procurement} Procurement', { managers: counts.MANAGER, engineers: counts.SITE_ENGINEER, procurement: counts.PROCUREMENT_OFFICER })}</p>
        {partial && <p className="aw-vignette__caption">{t('Composition of the members on this page.')}</p>}
      </Vignette>}>
      <Chips label={t('Filter by role')} value={role} onChange={setRole} options={[
        { value: 'ALL', label: t('All Members'), count: members.length },
        { value: 'MANAGER', label: t('Managers'), count: counts.MANAGER },
        { value: 'SITE_ENGINEER', label: t('Site Engineers'), count: counts.SITE_ENGINEER },
        { value: 'PROCUREMENT_OFFICER', label: t('Procurement Officers'), count: counts.PROCUREMENT_OFFICER },
      ]} />
      <div className="aw-search">
        <label htmlFor={searchId} className="sr-only">{t('Search members by name or identifier')}</label>
        <Symbol name="search" size={18} />
        <input id={searchId} type="search" value={search} maxLength={200} placeholder={t('Search by name or identifier…')} onChange={event => setSearch(event.target.value)} />
      </div>
    </Masthead>

    {message && <Notice tone="success">{message}</Notice>}
    {write.error && write.error.code !== 'PROJECT_MEMBER_ASSIGNED_TASK' && <Notice tone="error">{t(write.error.message)}</Notice>}
    {membersRead.status === 'loading' && <Loading label={t('members')} />}
    {membersRead.status === 'error' && <Failure error={membersRead.error} onRetry={membersRead.reload} />}
    {membersRead.status === 'ready' && (visible.length
      ? <ul className="aw-gallery aw-gallery--3" aria-label={t('Project members')}>{visible.map(member => {
        const self = member.userId === currentUserId?.toLowerCase()
        const manager = member.buyerRoles.includes('MANAGER')
        return <li key={member.userId} className="aw-card aw-member">
          <div className="aw-member__head">
            <Avatar name={member.fullName} tone={manager ? 'manager' : 'soft'} size="lg" />
            <div className="aw-member__identity"><h2><bdi>{member.fullName}</bdi></h2><ShortId value={member.userId} /></div>
            {self && <Pill tone="outline" mono>{t('You')}</Pill>}
          </div>
          <RoleBadges roles={member.buyerRoles} />
          <div className="aw-card__foot">
            <span className="aw-mono aw-muted">{t('Joined')} <Day value={member.joinedAt.slice(0, 10)} /></span>
            <button type="button" className="aw-text-btn aw-text-btn--danger" disabled={write.pending}
              aria-label={t('Remove {name}', { name: member.fullName })} onClick={() => { write.clear(); setMessage(null); setRemoval(member) }}>{t('Remove Member')}</button>
          </div>
        </li>
      })}</ul>
      : <Empty title={t('No matching members')} message={members.length ? t('Adjust your search query or role filter.') : t('This Project has no members yet.')} icon="group" />)}
    {membersRead.data && <Pager page={membersRead.data.page} onPage={setPage} label={t('Members pagination')} />}

    {adding && <AddMemberDrawer api={api} projectId={projectId} projectName={project?.name} onClose={() => setAdding(false)}
      onAdded={person => refresh(t('{name} was added to this Project.', { name: person.fullName }))} onDenied={membersRead.fail} />}
    {removal && <Dialog title={t('Remove Project member?')} busy={write.pending} tone="danger" onCancel={() => setRemoval(null)} actions={<>
      <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setRemoval(null)}>{t('Cancel')}</button>
      <button type="button" className="aw-btn aw-btn--danger" disabled={write.pending} onClick={remove}>{write.pending ? t('Removing…') : t('Remove Member')}</button></>}>
      <p>{t('Remove {name} from {project}? Their organization account and roles remain unchanged.', { name: removal.fullName, project: project?.name ?? t('this Project') })}</p>
      {removal.userId === currentUserId?.toLowerCase() && <p>{t('Your current organization-wide Manager authority is independent of this membership.')}</p>}
    </Dialog>}
    {conflict && <Dialog title={t('Removal blocked')} tone="danger" onCancel={() => setConflict(null)}
      actions={<button type="button" className="aw-btn aw-btn--primary" onClick={() => setConflict(null)}>{t('Understood')}</button>}>
      <p>{t('{name} still has unfinished Tasks in this Project. Reassign those Tasks before removing the membership.', { name: conflict.fullName })}</p>
      <a className="aw-text-link" href={`/projects/${projectId}/tasks`} onClick={followLink}>{t('Open the Task board')}</a>
    </Dialog>}
  </div>
}

function AddMemberDrawer({ api, projectId, projectName, onClose, onAdded, onDenied }) {
  const [draft, setDraft] = useState(''); const [query, setQuery] = useState({ search: '', page: 1 })
  const searchId = useId(); const write = useProjectWrite(); const [added, setAdded] = useState(0)
  const read = useProjectRead(useCallback(signal => api.eligible(projectId, { ...query, pageSize: 25 }, signal), [api, projectId, query]), null, undefined, added)
  async function add(person) {
    const result = await write.run(signal => api.add(projectId, person.userId, signal))
    if (result.ok) { onAdded(person); setAdded(value => value + 1) }
    else if ([403, 404].includes(result.error?.status)) { onClose(); onDenied(result.error) }
    else if ([409, 412, 428].includes(result.error?.status)) setAdded(value => value + 1)
  }
  return <Drawer kicker={t('Eligible organization users')} title={t('Add Project Member')} onClose={onClose} busy={write.pending}
    footer={<button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={write.pending}>{t('Close')}</button>}>
    <p className="aw-muted">{t('Only active organization users with eligible buyer roles who are not yet assigned to {project} appear below.', { project: projectName ?? t('this Project') })}</p>
    <form className="aw-search aw-search--block" role="search" onSubmit={event => { event.preventDefault(); setQuery({ search: draft.trim(), page: 1 }) }}>
      <label htmlFor={searchId} className="sr-only">{t('Search eligible people')}</label>
      <Symbol name="search" size={18} />
      <input id={searchId} type="search" value={draft} maxLength={200} placeholder={t('Search eligible people…')} onChange={event => setDraft(event.target.value)} />
      <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button>
    </form>
    {write.error && <Notice tone="error">{t(write.error.message)}</Notice>}
    {read.status === 'loading' && <Loading label={t('eligible people')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && (read.data.data.length
      ? <ul className="aw-list" aria-label={t('Eligible people')}>{read.data.data.map(person => <li key={person.userId} className="aw-list-row">
        <Avatar name={person.fullName} />
        <div className="aw-list-row__main"><p className="aw-strong"><bdi>{person.fullName}</bdi></p><ShortId value={person.userId} /><RoleBadges roles={person.buyerRoles} /></div>
        <button type="button" className="aw-btn aw-btn--primary aw-btn--small" disabled={write.pending}
          aria-label={t('Add {name}', { name: person.fullName })} onClick={() => add(person)}>{write.pending ? t('Adding…') : t('Add')}</button>
      </li>)}</ul>
      : <Empty title={t('No eligible people')} message={query.search ? t('No eligible people match this search.') : t('All eligible organization users are already on this project.')} icon="group" />)}
    {read.data && <Pager page={read.data.page} onPage={number => setQuery(value => ({ ...value, page: number }))} label={t('Eligible people pagination')} />}
  </Drawer>
}
