import { Link, Navigate } from 'react-router-dom'
import { useAuth } from '../lib/auth'
import { Button, Card, EmptyState, Spinner } from '../components/ui'

export function HomePage() {
  const { me, loading, logout } = useAuth()

  if (loading) {
    return (
      <div className="mx-auto max-w-3xl px-6 py-16">
        <Spinner />
      </div>
    )
  }

  if (!me) {
    return <Navigate to="/login" replace />
  }

  if (me.isPlatformManager) {
    return <Navigate to="/platform" replace />
  }

  if (me.organizations.length > 0) {
    return <Navigate to={`/org/${me.organizations[0].organizationId}`} replace />
  }

  return (
    <main className="mx-auto max-w-2xl px-6 py-16">
      <p className="text-sm font-semibold tracking-wide text-slate-500 uppercase">IncidentHub</p>
      <h1 className="mt-2 text-2xl font-semibold tracking-tight text-slate-900">
        Welcome, {me.displayName}
      </h1>
      <Card className="mt-6">
        <EmptyState
          title="You are not in an organization yet"
          description="An organization owner has to invite you by email. Once you receive an invitation link, open it while signed in to join."
        />
        <div className="mt-4 flex justify-end">
          <Button
            variant="secondary"
            onClick={() => {
              void logout()
            }}
          >
            Sign out
          </Button>
        </div>
      </Card>
      <p className="mt-4 text-center text-sm text-slate-500">
        Received an invitation? Open the link from your email in this browser.
      </p>
      <p className="mt-1 text-center text-sm text-slate-500">
        <Link to="/login" className="underline">
          Switch account
        </Link>
      </p>
    </main>
  )
}
