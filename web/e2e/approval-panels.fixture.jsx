import { createRoot } from 'react-dom/client'
import { useState } from 'react'
import { createAuthApi } from '../src/features/authentication/authApi.js'
import { createMaterialRequestApprovalApi } from '../src/features/material-requests/materialRequestApi.js'
import { MaterialRequestDecisionPanel, MaterialRequestHistoryPanel } from '../src/features/material-requests/MaterialRequestApprovalPanels.jsx'
import '../src/styles/tokens.css'
import '../src/styles/global.css'
import '../src/features/project-management/project-management.css'
import '../src/features/material-requests/material-requests.css'

const requestId = '019a2f32-1234-7000-8000-000000000020'
// The browser intercepts every request. No account, cookie or server is used.
const owner = createAuthApi({
  origin: 'https://buildpro.test',
  fetchImpl: (url, options) => fetch(new URL(url).pathname + new URL(url).search, options),
})
const api = createMaterialRequestApprovalApi(owner.authenticated)
const project = { active: true, check: async () => true, reload: () => {} }

export function Fixture() {
  const [active, setActive] = useState(true)
  const [resource, setResource] = useState(requestId)
  const history = new URLSearchParams(location.search).has('history')
  const Panel = history ? MaterialRequestHistoryPanel : MaterialRequestDecisionPanel
  async function signOut() {
    setActive(false)
    await owner.logout()
  }
  return <main className="projects-page">
    {active ? <>
      <button onClick={signOut}>Sign out</button>
      <button onClick={() => setResource(requestId.slice(0, -1) + '1')}>Open another request</button>
      <Panel key={resource} api={api} requestId={resource} project={project} />
    </> : <h1>Signed out</h1>}
  </main>
}

createRoot(document.getElementById('root')).render(<Fixture />)
