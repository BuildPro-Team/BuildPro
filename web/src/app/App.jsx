import { AppLayout } from '../layouts/AppLayout.jsx'
import { DashboardPage } from '../features/dashboard/DashboardPage.jsx'

export default function App() {
  return (
    <AppLayout>
      <DashboardPage />
    </AppLayout>
  )
}
