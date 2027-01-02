import { useCallback, useEffect, useRef, useState } from 'react'
import { BuyerRoles, ProjectConfirm, ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectNotice, ProjectPagination } from './ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from './useProjectRequests.js'
import { t } from '../../i18n/i18n.js'

const defaults = () => ({ search: '', page: 1, pageSize: 25, direction: 'asc' })

export function ProjectMembers({ api, projectId, currentUserId, onDenied, onChanged }) {
  const [query, setQuery] = useState(defaults); const [adding, setAdding] = useState(false); const [version, setVersion] = useState(0)
  const heading = useRef(null)
  const [confirmation, setConfirmation] = useState(null); const [message, setMessage] = useState(null)
  const load = useCallback(signal => api.members(projectId, query, signal), [api, projectId, query])
  const read = useProjectRead(load, null, undefined, version); const write = useProjectWrite()
  useEffect(() => { if ([403, 404].includes(read.error?.status)) onDenied(read.error) }, [read.error, onDenied])
  function changed(text) { setMessage(text); setQuery(previous => ({ ...previous, page: 1 })); setVersion(previous => previous + 1); onChanged?.() }
  async function remove() {
    const member = confirmation
    const result = await write.run(signal => api.remove(projectId, member, signal))
    if (result.ok) { setConfirmation(null); changed('Member removed.'); requestAnimationFrame(() => heading.current?.focus()) }
    else if (result.error) {
      setConfirmation(null)
      if ([403, 404].includes(result.error.status)) onDenied(result.error)
      else { changed(null); read.reload() }
    }
  }
  return <section className="project-panel" aria-labelledby="project-members-title">
    <div className="project-section-header"><div><h2 ref={heading} tabIndex={-1} id="project-members-title">{t("Project members")}</h2><p className="project-hint">{t("Manage access, including after Project completion.")}</p></div><div className="project-actions"><button className="auth-secondary" disabled={write.pending} onClick={() => changed(null)}>{t("Refresh members")}</button><button className="auth-secondary" aria-expanded={adding} onClick={() => setAdding(value => !value)}>{adding ? t('Close member picker') : t('Add members')}</button></div></div>
    <ProjectNotice error={write.error} />{message && <ProjectNotice>{t(message)}</ProjectNotice>}
    {adding && <EligibleMemberPicker version={version} api={api} projectId={projectId} onAdded={() => changed('Member added.')} onDenied={onDenied} />}
    <ProjectFilters label={t("Members")} query={query} onChange={setQuery} />
    {read.status === 'loading' && <ProjectLoading label={t("Members")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && <>
      {read.data.data.length ? <ul className="project-member-list" aria-label={t("Project members")}>{read.data.data.map(member => <li key={member.userId}>
        <div className="project-person"><strong>{member.fullName}{member.userId === currentUserId ? t(' (you)') : ''}</strong><BuyerRoles roles={member.buyerRoles} /><p>{t("Joined")}{' '}<ProjectDate value={member.joinedAt} /></p></div>
        <button className="auth-secondary project-remove" disabled={write.pending} aria-label={t('Remove {name}', { name: member.fullName })} onClick={() => { write.clear(); setMessage(null); setConfirmation(member) }}>{t("Remove")}</button>
      </li>)}</ul> : <p className="project-state">{t("No members match this search.")}</p>}
      <ProjectPagination page={read.data.page} label={t("Members")} onPage={page => setQuery(previous => ({ ...previous, page }))} />
    </>}
    {confirmation && <ProjectConfirm title={t("Remove Project member?")} confirmLabel={t("Remove member")} pending={write.pending} onConfirm={remove} onCancel={() => setConfirmation(null)}>
      <p>{t('Remove {name} from this Project?', { name: confirmation.fullName })}</p>{confirmation.userId === currentUserId && <p>{t("Your current organization-wide Manager authority is independent of this membership.")}</p>}
    </ProjectConfirm>}
  </section>
}

function EligibleMemberPicker({ api, projectId, onAdded, onDenied, version }) {
  const [query, setQuery] = useState(defaults)
  const load = useCallback(signal => api.eligible(projectId, query, signal), [api, projectId, query])
  const read = useProjectRead(load, null, undefined, version); const write = useProjectWrite()
  useEffect(() => { if ([403, 404].includes(read.error?.status)) onDenied(read.error) }, [read.error, onDenied])
  async function add(userId) {
    const result = await write.run(signal => api.add(projectId, userId, signal))
    if (result.ok) onAdded()
    else if (result.error) {
      if ([403, 404].includes(result.error.status)) onDenied(result.error)
      else if ([409, 412, 428].includes(result.error.status)) read.reload()
    }
  }
  return <section className="project-picker" aria-labelledby="eligible-title"><h3 id="eligible-title">{t("Eligible people")}</h3><p className="project-hint">{t("Active eligible people from this Project’s organization, excluding current members.")}</p>
    <ProjectFilters label={t("Eligible people")} query={query} onChange={setQuery} /><ProjectNotice error={write.error} />
    {read.status === 'loading' && <ProjectLoading label={t("Eligible people")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && <>
      {read.data.data.length ? <ul className="project-member-list" aria-label={t("Eligible people")}>{read.data.data.map(user => <li key={user.userId}><div className="project-person"><strong>{user.fullName}</strong><BuyerRoles roles={user.buyerRoles} /></div><button className="auth-secondary" disabled={write.pending} aria-label={t('Add {name}', { name: user.fullName })} onClick={() => add(user.userId)}>{write.pending ? t('Adding…') : t('Add')}</button></li>)}</ul> : <p className="project-state">{t("No eligible people match this search.")}</p>}
      <ProjectPagination page={read.data.page} label={t("Eligible people")} onPage={page => setQuery(previous => ({ ...previous, page }))} />
    </>}
  </section>
}
