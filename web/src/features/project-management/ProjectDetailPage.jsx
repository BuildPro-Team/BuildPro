import { RecordImage } from '../../components/RecordImage.jsx'
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { followLink, newConversationPath } from '../../app/navigation.js'
import { ProjectConfirm, ProjectDate, ProjectFailure, ProjectLoading, ProjectNameForm, ProjectNotice, ProjectStatus } from './ProjectControls.jsx'
import { ProjectMembers } from './ProjectMembers.jsx'
import { useProjectRead, useProjectWrite } from './useProjectRequests.js'
import { t } from '../../i18n/i18n.js'
import { WorkspaceActions } from '../../layouts/WorkspaceChrome.jsx'
import { useWorkspacePageTitle } from '../../layouts/workspaceChromeContext.js'

export function ProjectDetailPage({ api, projectId, manager, buyerRfqs, currentUserId, initial, onInitialUsed }) {
  useEffect(() => { if (initial) onInitialUsed() }, [initial, onInitialUsed])
  const [editing, setEditing] = useState(false); const [draft, setDraft] = useState(''); const [confirmation, setConfirmation] = useState(null)
  const [message, setMessage] = useState(null); const write = useProjectWrite()
  const renameButton = useRef(null); const title = useRef(null)
  const restoreRenameFocus = useRef(false)
  const onError = useCallback(error => { if ([403, 404].includes(error.status)) { setConfirmation(null); setEditing(false); setDraft(''); setMessage(null) } }, [])
  const load = useCallback(signal => api.detail(projectId, signal), [api, projectId]); const read = useProjectRead(load, initial, onError)
  useWorkspacePageTitle(read.status === 'ready' ? read.data.project.name : null)
  const denied = read.fail
  useLayoutEffect(() => {
    if (editing || write.pending || !restoreRenameFocus.current) return
    restoreRenameFocus.current = false
    renameButton.current?.focus()
  }, [editing, write.pending])

  async function rename(name) {
    const result = await write.run(signal => api.rename(projectId, name, read.data.etag, signal))
    if (result.ok) {
      restoreRenameFocus.current = true
      read.replace(result.value)
      setEditing(false)
      setMessage('Project name saved.')
    } else if (result.error) reconcile(result.error)
  }
  function reconcile(error) {
    setConfirmation(null)
    if ([403, 404].includes(error.status)) denied(error)
    else if ([409, 412, 428].includes(error.status)) { read.reload(); setMessage('Latest details are being loaded. Your unsaved name is kept; review it before submitting again.') }
  }
  async function complete() {
    const result = await write.run(signal => api.complete(projectId, confirmation.etag, signal))
    if (result.ok) { read.replace(result.value); setConfirmation(null); setEditing(false); setMessage('Project completed. Membership administration remains available.'); requestAnimationFrame(() => title.current?.focus()) }
    else if (result.error) reconcile(result.error)
  }
  return <section className="projects-page">
    <a className="project-text-link project-back" href="/projects" onClick={followLink}>{t("← Back to Projects")}</a>
    {read.status === 'loading' && <ProjectLoading label={t("Project details")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    {message && <ProjectNotice>{t(message)}</ProjectNotice>}
    {!editing && read.status === 'ready' && <ProjectNotice error={write.error} />}
    {write.error && read.status === 'ready' && <button className="auth-secondary" onClick={read.reload}>{t("Reload latest details")}</button>}
    {read.status === 'ready' && <>
      <header className="project-page-header project-hero"><div><ProjectStatus status={read.data.project.status} /><h1 ref={title} tabIndex={-1}>{read.data.project.name}</h1><p>{t("Created")}{' '}<ProjectDate value={read.data.project.createdAt} /></p></div>
        {manager && read.data.project.status === 'ACTIVE' && <WorkspaceActions><div className="project-actions"><button ref={renameButton} className="auth-secondary" disabled={write.pending || editing} onClick={() => { write.clear(); setDraft(read.data.project.name); setEditing(true); setMessage(null) }}>{t("Rename Project")}</button><button className="auth-primary" disabled={write.pending || editing} onClick={() => { write.clear(); setConfirmation({ etag: read.data.etag, name: read.data.project.name }) }}>{t("Complete Project")}</button></div></WorkspaceActions>}
      </header>
      <RecordImage kind="projects" id={projectId} className="bp-record-photo" alt={t('Project image')}
        edit={manager && read.data.project.status === 'ACTIVE' && !editing && !write.pending} onChanged={read.reload} />
      <ul className="project-areas" aria-label={t("Project workspace areas")}>
        <li><a className="project-text-link" href={`/projects/${projectId}/tasks`} onClick={followLink}>{t("Tasks")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>
        <li><a className="project-text-link" href={`/projects/${projectId}/material-requests`} onClick={followLink}>{t("Material Requests")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>
        <li><a className="project-text-link" href={newConversationPath('PROJECT', projectId)} onClick={followLink}>{t("Start conversation")}</a></li>
        {buyerRfqs && <li><a className="project-text-link" href={`/projects/${projectId}/rfqs`} onClick={followLink}>{t("Requests for Quotation")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>}
        {manager && <li><a className="project-text-link" href={`/projects/${projectId}/team`} onClick={followLink}>{t("Project Team")}</a></li>}
        {manager && <li><a className="project-text-link" href={`/projects/${projectId}/approvals`} onClick={followLink}>{t("Approval Center")}</a></li>}
      </ul>
      {read.data.project.status === 'COMPLETED' && <p className="project-readonly">{t("This Project is completed. Its business details are read-only.")}</p>}
      {editing && manager && read.data.project.status === 'ACTIVE' && <section className="project-panel"><h2>{t("Rename Project")}</h2><ProjectNameForm label={t("New Project name")} value={draft} onChange={setDraft} onSubmit={rename} onCancel={() => { setEditing(false); write.clear(); requestAnimationFrame(() => renameButton.current?.focus()) }} pending={write.pending} error={write.error} submitLabel={t("Save name")} /></section>}
      {manager ? <ProjectMembers api={api} projectId={projectId} currentUserId={currentUserId} onDenied={denied} /> : <p className="project-readonly">{t("You have read-only access to this Project.")}</p>}
    </>}
    {confirmation && <ProjectConfirm title={t("Complete Project?")} confirmLabel={t("Confirm completion")} pending={write.pending} onConfirm={complete} onCancel={() => setConfirmation(null)}><p>{t('Complete {name}? Its name and business details will become read-only. This action cannot be reversed.', { name: confirmation.name })}</p><p>{t("You can still manage Project membership.")}</p></ProjectConfirm>}
  </section>
}
