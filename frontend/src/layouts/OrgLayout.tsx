import { useEffect, useState } from 'react'
import { Link, NavLink, Outlet, useNavigate, useParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import { useAuth } from '../lib/auth'
import { Badge, Button, cx, ErrorBox, Spinner } from '../components/ui'

type Organization = {
  id: string
  name: string
  slug: string
  createdAt: string
  myRole?: string
}

const tabs = [
  { to: '', label: 'Overview', end: true },
  { to: 'services', label: 'Services', end: false },
  { to: 'incidents', label: 'Incidents', end: false },
  { to: 'status-page', label: 'Status page', end: false },
  { to: 'settings', label: 'Settings', end: false },
]

export function OrgLayout() {
  const { orgId } = useParams()
  const { me, logout } = useAuth()
  const navigate = useNavigate()
  const [organization, setOrganization] = useState<Organization | null>(null)
  const [error, setError] = useState('')

  useEffect(() => {
    let cancelled = false
    setOrganization(null)
    setError('')

    api<Organization>(`/api/organizations/${orgId}`)
      .then((data) => {
        if (!cancelled) setOrganization(data)
      })
      .catch((err: unknown) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : 'Could not load the organization.')
      })

    return () => {
      cancelled = true
    }
  }, [orgId])

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  if (error) {
    return (
      <div className="mx-auto max-w-3xl px-6 py-16">
        <ErrorBox message={error} />
        <Button variant="secondary" className="mt-4" onClick={() => navigate('/')}>
          Back to my workspaces
        </Button>
      </div>
    )
  }

  if (!organization) {
    return (
      <div className="mx-auto max-w-3xl px-6 py-16">
        <Spinner label="Loading organization…" />
      </div>
    )
  }

  return (
    <div className="min-h-screen">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-3 px-4 py-4 sm:px-8">
          <div className="flex items-center gap-3">
            <Link to="/" className="text-sm font-semibold tracking-wide text-slate-900 uppercase">
              IncidentHub
            </Link>
            <span className="text-slate-300">/</span>
            <div>
              <p className="text-sm font-semibold text-slate-900">{organization.name}</p>
              <p className="text-xs text-slate-500">/{organization.slug}</p>
            </div>
            {organization.myRole && (
              <Badge label={organization.myRole} tone={organization.myRole === 'Owner' ? 'ok' : 'neutral'} />
            )}
          </div>
          <div className="flex items-center gap-2">
            {me && me.organizations.length > 1 && (
              <select
                aria-label="Switch organization"
                className="rounded-lg border-0 bg-white px-2 py-1.5 text-sm ring-1 ring-inset ring-slate-300"
                value={orgId}
                onChange={(event) => navigate(`/org/${event.target.value}`)}
              >
                {me.organizations.map((membership) => (
                  <option key={membership.organizationId} value={membership.organizationId}>
                    {membership.organizationName}
                  </option>
                ))}
              </select>
            )}
            {me?.isPlatformManager && (
              <Link to="/platform" className="text-sm font-medium text-slate-600 hover:text-slate-900">
                Platform console
              </Link>
            )}
            <Button variant="ghost" onClick={handleLogout}>
              Sign out
            </Button>
          </div>
        </div>
        <nav className="mx-auto flex max-w-6xl gap-1 px-4 sm:px-8" aria-label="Organization navigation">
          {tabs.map((tab) => (
            <NavLink
              key={tab.label}
              to={tab.to ? `/org/${orgId}/${tab.to}` : `/org/${orgId}`}
              end={tab.end}
              className={({ isActive }) =>
                cx(
                  '-mb-px border-b-2 px-3 py-2 text-sm font-medium',
                  isActive
                    ? 'border-slate-900 text-slate-900'
                    : 'border-transparent text-slate-500 hover:border-slate-300 hover:text-slate-800',
                )
              }
            >
              {tab.label}
            </NavLink>
          ))}
        </nav>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-8 sm:px-8">
        <Outlet context={{ organization }} />
      </main>
    </div>
  )
}
