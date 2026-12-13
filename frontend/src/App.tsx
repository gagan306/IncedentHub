import { Navigate, Outlet, Route, Routes, useLocation } from 'react-router-dom'
import { Spinner } from './components/ui'
import { PlatformLayout } from './layouts/PlatformLayout'
import { OrgLayout } from './layouts/OrgLayout'
import { useAuth } from './lib/auth'
import { HomePage } from './pages/HomePage'
import { InvitePage, NotFoundPage } from './pages/InvitePage'
import { LoginPage, RegisterPage } from './pages/AuthPages'
import { MonitorDetailPage } from './pages/MonitorDetailPage'
import { PlatformDashboardPage } from './pages/platform/PlatformDashboardPage'
import { PlatformMonitorsPage } from './pages/platform/PlatformMonitorsPage'
import { OrgOverviewPage } from './pages/org/OrgOverviewPage'
import { OrgServicesPage } from './pages/org/OrgServicesPage'
import { OrgSettingsPage } from './pages/org/OrgSettingsPage'
import { IncidentsPage } from './pages/org/IncidentsPage'
import { IncidentDetailPage } from './pages/org/IncidentDetailPage'
import { StatusPageSettingsPage } from './pages/org/StatusPageSettingsPage'
import { PublicStatusPage } from './pages/PublicStatusPage'

function RequireAuth() {
  const { me, loading } = useAuth()
  const location = useLocation()

  if (loading) {
    return (
      <div className="mx-auto max-w-3xl px-6 py-16">
        <Spinner label="Checking your session…" />
      </div>
    )
  }

  if (!me) {
    return <Navigate to="/login" state={{ from: location.pathname }} replace />
  }

  return <Outlet />
}

function RequirePlatform() {
  const { me } = useAuth()
  if (!me?.isPlatformManager) {
    return <Navigate to="/" replace />
  }
  return <Outlet />
}

function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/invite/:token" element={<InvitePage />} />
      <Route path="/status/:slug" element={<PublicStatusPage />} />

      <Route element={<RequireAuth />}>
        <Route path="/" element={<HomePage />} />

        <Route element={<RequirePlatform />}>
          <Route path="/platform" element={<PlatformLayout />}>
            <Route index element={<PlatformDashboardPage />} />
            <Route path="monitors" element={<PlatformMonitorsPage />} />
            <Route path="monitors/:id" element={<MonitorDetailPage />} />
          </Route>
        </Route>

        <Route path="/org/:orgId" element={<OrgLayout />}>
          <Route index element={<OrgOverviewPage />} />
          <Route path="services" element={<OrgServicesPage />} />
          <Route path="incidents" element={<IncidentsPage />} />
          <Route path="incidents/:id" element={<IncidentDetailPage />} />
          <Route path="status-page" element={<StatusPageSettingsPage />} />
          <Route path="settings" element={<OrgSettingsPage />} />
          <Route path="monitors/:id" element={<MonitorDetailPage />} />
        </Route>
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}

export default App
