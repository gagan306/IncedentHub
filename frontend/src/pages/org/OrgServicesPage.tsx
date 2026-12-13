import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatRelative } from '../../lib/format'
import { useRealtime } from '../../lib/realtime'
import {
  Badge,
  Card,
  EmptyState,
  ErrorBox,
  MonitorStatusBadge,
  PageHeader,
  ServiceStatusBadge,
  Spinner,
} from '../../components/ui'

type Monitor = {
  id: string
  name: string
  url: string
  method: string
  isEnabled: boolean
  status: string
  lastCheckedAt: string | null
}

type Service = {
  id: string
  name: string
  description: string | null
  groupName: string | null
  currentStatus: string
  monitors: Monitor[]
}

export function OrgServicesPage() {
  const { orgId } = useParams()
  const [services, setServices] = useState<Service[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    setError('')
    try {
      setServices(await api<Service[]>(`/api/organizations/${orgId}/services`))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load services.')
    } finally {
      setLoading(false)
    }
  }, [orgId])

  useEffect(() => {
    void load()
  }, [load])

  const live = useRealtime(orgId, {
    onMonitorChanged: () => {
      void load()
    },
  })

  if (loading) return <Spinner label="Loading services…" />

  return (
    <div>
      <PageHeader
        title="Services"
        description="Services assigned to this organization and their monitors. Changes are made by the Platform Manager."
        actions={<Badge label={live ? 'Live updates on' : 'Live updates offline'} tone={live ? 'ok' : 'neutral'} />}
      />
      {error && <ErrorBox message={error} />}
      {!error && services.length === 0 && (
        <EmptyState
          title="No services assigned yet"
          description="A Platform Manager can create services and link them to this organization."
        />
      )}
      <div className="space-y-4">
        {services.map((service) => (
          <Card key={service.id}>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <div className="flex flex-wrap items-center gap-2">
                  <h2 className="font-medium text-slate-900">{service.name}</h2>
                  <ServiceStatusBadge status={service.currentStatus} />
                </div>
                <p className="mt-0.5 text-sm text-slate-500">
                  {service.groupName ? `${service.groupName} · ` : ''}
                  {service.description || 'No description'}
                </p>
              </div>
            </div>
            {service.monitors.length === 0 ? (
              <p className="mt-3 text-sm text-slate-500">No monitors in this service.</p>
            ) : (
              <ul className="mt-3 divide-y divide-slate-100">
                {service.monitors.map((monitor) => (
                  <li key={monitor.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                    <div>
                      <div className="flex items-center gap-2">
                        <Link
                          to={`/org/${orgId}/monitors/${monitor.id}`}
                          className="text-sm font-medium text-slate-900 hover:underline"
                        >
                          {monitor.name}
                        </Link>
                        <MonitorStatusBadge status={monitor.status} />
                        {!monitor.isEnabled && <Badge label="Paused" tone="warn" />}
                      </div>
                      <p className="text-xs text-slate-500">
                        {monitor.method} {monitor.url} · last check {formatRelative(monitor.lastCheckedAt)}
                      </p>
                    </div>
                    <Link to={`/org/${orgId}/monitors/${monitor.id}`} className="text-sm text-slate-600 underline">
                      Uptime & history
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        ))}
      </div>
    </div>
  )
}
