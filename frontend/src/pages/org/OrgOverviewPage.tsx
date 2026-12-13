import { useEffect, useState } from 'react'
import { Link, useOutletContext, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatDateTime } from '../../lib/format'
import { Card, ErrorBox, PageHeader, Spinner } from '../../components/ui'

type Organization = { id: string; name: string; slug: string; createdAt: string; myRole?: string }

type Overview = {
  services: number
  monitors: number
  monitorsDown: number
  members: number
}

export function OrgOverviewPage() {
  const { organization } = useOutletContext<{ organization: Organization }>()
  const { orgId } = useParams()
  const [overview, setOverview] = useState<Overview | null>(null)
  const [error, setError] = useState('')

  useEffect(() => {
    let cancelled = false
    api<Overview>(`/api/organizations/${orgId}/overview`)
      .then((data) => {
        if (!cancelled) setOverview(data)
      })
      .catch((err: unknown) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : 'Could not load the overview.')
      })
    return () => {
      cancelled = true
    }
  }, [orgId])

  return (
    <div>
      <PageHeader
        title={organization.name}
        description={`Organization workspace · created ${formatDateTime(organization.createdAt)}`}
      />
      {error && <ErrorBox message={error} />}
      {!overview && !error && <Spinner label="Loading overview…" />}
      {overview && (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Card>
            <p className="text-sm text-slate-500">Services</p>
            <p className="mt-1 text-3xl font-semibold">{overview.services}</p>
            <Link to={`/org/${orgId}/services`} className="mt-2 inline-block text-sm text-slate-600 underline">
              View services
            </Link>
          </Card>
          <Card>
            <p className="text-sm text-slate-500">Monitors</p>
            <p className="mt-1 text-3xl font-semibold">{overview.monitors}</p>
            <p className="mt-2 text-xs text-slate-500">Active, non-archived monitors</p>
          </Card>
          <Card>
            <p className="text-sm text-slate-500">Monitors down</p>
            <p className={`mt-1 text-3xl font-semibold ${overview.monitorsDown > 0 ? 'text-red-600' : ''}`}>
              {overview.monitorsDown}
            </p>
            <p className="mt-2 text-xs text-slate-500">Past their failure threshold</p>
          </Card>
          <Card>
            <p className="text-sm text-slate-500">Members</p>
            <p className="mt-1 text-3xl font-semibold">{overview.members}</p>
            <Link to={`/org/${orgId}/settings`} className="mt-2 inline-block text-sm text-slate-600 underline">
              Manage members
            </Link>
          </Card>
        </div>
      )}
    </div>
  )
}
