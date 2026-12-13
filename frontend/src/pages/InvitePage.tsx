import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import { useAuth } from '../lib/auth'
import { Button, Card, ErrorBox, Spinner } from '../components/ui'

type Preview = {
  organizationName: string
  email: string
  role: string
  expiresAt: string
  isExpired: boolean
  isAccepted: boolean
}

export function InvitePage() {
  const { token } = useParams()
  const { me, loading, refresh } = useAuth()
  const navigate = useNavigate()
  const [preview, setPreview] = useState<Preview | null>(null)
  const [error, setError] = useState('')
  const [accepting, setAccepting] = useState(false)

  useEffect(() => {
    let cancelled = false
    api<Preview>(`/api/invitations/${token}`)
      .then((data) => {
        if (!cancelled) setPreview(data)
      })
      .catch((err: unknown) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : 'Could not load the invitation.')
      })
    return () => {
      cancelled = true
    }
  }, [token])

  async function accept() {
    setAccepting(true)
    setError('')
    try {
      const result = await api<{ organizationId: string }>(`/api/invitations/${token}/accept`, { method: 'POST' })
      await refresh()
      navigate(`/org/${result.organizationId}`)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not accept the invitation.')
    } finally {
      setAccepting(false)
    }
  }

  const emailMismatch = me && preview && me.email.toLowerCase() !== preview.email.toLowerCase()

  return (
    <main className="flex min-h-screen items-center justify-center px-4 py-12">
      <div className="w-full max-w-md">
        <Card title="Organization invitation">
          {error && <ErrorBox message={error} />}
          {!preview && !error && <Spinner label="Loading invitation…" />}
          {preview && (
            <div className="space-y-4">
              <p className="text-sm text-slate-600">
                You are invited to join <strong className="text-slate-900">{preview.organizationName}</strong> as{' '}
                <strong className="text-slate-900">{preview.role}</strong>.
              </p>
              <p className="text-sm text-slate-500">
                Invitation for <span className="font-medium text-slate-700">{preview.email}</span> · expires{' '}
                {new Date(preview.expiresAt).toLocaleString()}
              </p>

              {preview.isAccepted && <ErrorBox message="This invitation was already accepted." />}
              {preview.isExpired && !preview.isAccepted && <ErrorBox message="This invitation has expired." />}

              {loading ? (
                <Spinner label="Checking your session…" />
              ) : !me ? (
                <div className="space-y-2">
                  <p className="text-sm text-slate-600">Sign in or register with the invited email to accept.</p>
                  <div className="flex gap-2">
                    <Button className="flex-1" onClick={() => navigate('/login', { state: { from: `/invite/${token}` } })}>
                      Sign in
                    </Button>
                    <Button
                      variant="secondary"
                      className="flex-1"
                      onClick={() => navigate('/register', { state: { from: `/invite/${token}` } })}
                    >
                      Register
                    </Button>
                  </div>
                </div>
              ) : emailMismatch ? (
                <div className="space-y-2">
                  <ErrorBox message={`You are signed in as ${me.email}. Sign in as ${preview.email} to accept.`} />
                  <Button variant="secondary" className="w-full" onClick={() => navigate('/login')}>
                    Switch account
                  </Button>
                </div>
              ) : (
                <Button
                  className="w-full"
                  disabled={accepting || preview.isExpired || preview.isAccepted}
                  onClick={accept}
                >
                  {accepting ? 'Joining…' : `Join ${preview.organizationName}`}
                </Button>
              )}
            </div>
          )}
          <p className="mt-4 text-center text-sm text-slate-500">
            <Link to="/" className="underline">
              Back to IncidentHub
            </Link>
          </p>
        </Card>
      </div>
    </main>
  )
}

export function NotFoundPage() {
  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-2 px-4">
      <p className="text-sm font-semibold tracking-wide text-slate-500 uppercase">IncidentHub</p>
      <h1 className="text-2xl font-semibold text-slate-900">Page not found</h1>
      <Link to="/" className="text-sm text-slate-600 underline">
        Go home
      </Link>
    </main>
  )
}
