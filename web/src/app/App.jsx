import { AppLayout } from '../layouts/AppLayout.jsx'
import { AuthenticationGate } from '../features/authentication/AuthenticationGate.jsx'
import { AccountPage } from '../features/authentication/AccountPage.jsx'

export default function App() {
  return <AuthenticationGate>{auth => <AppLayout user={auth.current.user} onLogout={auth.logout}><AccountPage current={auth.current} onCheck={auth.retry} /></AppLayout>}</AuthenticationGate>
}
