import { useState } from 'react'
import { ProjectNameForm } from './ProjectControls.jsx'
import { useProjectWrite } from './useProjectRequests.js'
import { t } from '../../i18n/i18n.js'

export function ProjectCreateForm({ api, onCreated, onCancel, onDenied }) {
  const [name, setName] = useState(''); const write = useProjectWrite()
  async function submit(value) {
    const result = await write.run(signal => api.create(value, signal))
    if (result.ok) onCreated(result.value)
    else if ([403, 404].includes(result.error?.status)) onDenied(result.error)
  }
  return <section className="project-panel" aria-labelledby="create-project-title"><h2 id="create-project-title">{t("Create Project")}</h2><p className="project-hint">{t("Your organization and creator membership are assigned by BuildPro.")}</p>
    <ProjectNameForm value={name} onChange={setName} onSubmit={submit} onCancel={onCancel} pending={write.pending} error={write.error} submitLabel={t("Create Project")} />
  </section>
}
