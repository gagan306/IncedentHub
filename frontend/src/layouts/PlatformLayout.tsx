import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../lib/auth'
import { Button, cx } from '../components/ui'

const links = [
  { to: '/platform', label: 'Overview', end: true },
  { to: '/platform/monitors', label: 'Endpoints', end: false },
]

export function PlatformLayout() {
  const { me, logout } = useAuth()
  const navigate = useNavigate()

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  return (
    <div className="min-h-screen lg:flex">
      <aside className="border-b border-slate-200 bg-white lg:w-64 lg:shrink-0 lg:border-r lg:border-b-0">
        <div className="flex items-center justify-between px-5 py-4">
          <div>
            <p className="text-sm font-semibold tracking-wide text-slate-900 uppercase">IncidentHub</p>
            <p className="text-xs text-slate-500">Platform console</p>
          </div>
          <Button variant="ghost" className="lg:hidden" onClick={handleLogout}>
            Sign out
          </Button>
        </div>
        <nav className="flex gap-1 overflow-x-auto px-3 pb-3 lg:flex-col" aria-label="Platform navigation">
          {links.map((link) => (
            <NavLink
              key={link.to}
              to={link.to}
              end={link.end}
              className={({ isActive }) =>
                cx(
                  'rounded-lg px-3 py-2 text-sm font-medium whitespace-nowrap',
                  isActive ? 'bg-slate-900 text-white' : 'text-slate-600 hover:bg-slate-100',
                )
              }
            >
              {link.label}
            </NavLink>
          ))}
        </nav>
        <div className="hidden border-t border-slate-100 px-5 py-4 lg:block">
          <p className="truncate text-sm font-medium text-slate-800">{me?.displayName}</p>
          <p className="truncate text-xs text-slate-500">{me?.email}</p>
          <Button variant="secondary" className="mt-3 w-full" onClick={handleLogout}>
            Sign out
          </Button>
        </div>
      </aside>
      <main className="min-w-0 flex-1 px-4 py-8 sm:px-8">
        <div className="mx-auto max-w-6xl">
          <Outlet />
        </div>
      </main>
    </div>
  )
}
