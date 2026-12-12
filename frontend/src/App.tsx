import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from '@/lib/auth'
import { ProjectProvider } from '@/lib/project'
import { Layout } from '@/components/Layout'
import { PageLoading } from '@/components/ui/misc'
import Login from '@/pages/Login'
import Dashboard from '@/pages/Dashboard'
import Services from '@/pages/Services'
import ServiceDetail from '@/pages/ServiceDetail'
import Incidents from '@/pages/Incidents'
import IncidentDetail from '@/pages/IncidentDetail'
import Logs from '@/pages/Logs'
import Dependencies from '@/pages/Dependencies'
import SettingsPage from '@/pages/Settings'
import Admin from '@/pages/Admin'
import DemoLab from '@/pages/DemoLab'

export default function App() {
  const { user, loading, isAdmin } = useAuth()
  if (loading) return <PageLoading />
  if (!user) return <Login />
  return (
    <ProjectProvider>
      <Routes>
        <Route element={<Layout />}>
          <Route index element={<Dashboard />} />
          <Route path="services" element={<Services />} />
          <Route path="services/:serviceId" element={<ServiceDetail />} />
          <Route path="incidents" element={<Incidents />} />
          <Route path="incidents/:incidentId" element={<IncidentDetail />} />
          <Route path="logs" element={<Logs />} />
          <Route path="dependencies" element={<Dependencies />} />
          <Route path="settings" element={<SettingsPage />} />
          <Route path="demo" element={<DemoLab />} />
          {isAdmin && <Route path="admin" element={<Admin />} />}
          <Route path="*" element={<Navigate to="/" replace />} />
        </Route>
      </Routes>
    </ProjectProvider>
  )
}
