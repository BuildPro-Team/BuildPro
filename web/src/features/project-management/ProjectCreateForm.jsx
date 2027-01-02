import { useLayoutEffect, useRef, useState } from 'react'
import { ProjectNameForm } from './ProjectControls.jsx'
import { useProjectWrite } from './useProjectRequests.js'
import { Symbol } from '../../components/Symbol.jsx'
import { t } from '../../i18n/i18n.js'

// Name-only Create Project dialog (03 · Projects Portfolio). The organization and creator membership are
// assigned by the server; the form keeps the existing validation, pending and denial handling.
export function ProjectCreateForm({ api, onCreated, onCancel, onDenied }) {
  const [name, setName] = useState(''); const write = useProjectWrite()
  const dialog = useRef(null)
  // Opened in a layout effect, before the name field's own autofocus effect, so focus lands in the field.
  useLayoutEffect(() => {
    const element = dialog.current
    element.showModal()
    return () => element.close()
  }, [])
  async function submit(value) {
    const result = await write.run(signal => api.create(value, signal))
    if (result.ok) onCreated(result.value)
    else if ([403, 404].includes(result.error?.status)) onDenied(result.error)
  }
  return <dialog ref={dialog} className="project-dialog" aria-labelledby="create-project-title" aria-describedby="create-project-hint"
    onCancel={event => { event.preventDefault(); if (!write.pending) onCancel() }}>
    <header className="project-dialog__header">
      <div>
        <h2 id="create-project-title">{t("Create New Project")}</h2>
        <p className="project-hint" id="create-project-hint">{t("Only the project name is required to initialize an active workspace. Your organization and creator membership are assigned by BuildPro.")}</p>
      </div>
      <button type="button" className="project-dialog__close" aria-label={t("Close")} disabled={write.pending} onClick={onCancel}><Symbol name="close" size={18} /></button>
    </header>
    <ProjectNameForm value={name} onChange={setName} onSubmit={submit} onCancel={onCancel} pending={write.pending} error={write.error} submitLabel={t("Create Project")} cancelFirst />
  </dialog>
}
