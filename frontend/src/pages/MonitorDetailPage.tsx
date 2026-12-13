import { useCallback, useEffect, useState } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import { formatDateTime, formatInterval, formatPercent, formatRelative } from '../lib/format'
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  MonitorStatusBadge,
  PageHeader,
  Select,
  Spinner,
  UptimeBar,
} from '../components/ui'

type Monitor = {
  id: string
  name: string
  url: string
  method: string
  checkIntervalSeconds: number
  timeoutSeconds: number
  expectedStatusCode: number
  failureThreshold: number
  recoveryThreshold: number
  isEnabled: boolean
  isArchived: boolean
  status: string
  consecutiveFailures: number
  consecutiveSuccesses: number
  lastCheckedAt: string | null
  serviceId: string
  serviceName: string
  organizationId: string | null
  organizationName: string | null
}

type Check = {
  id: string
  checkedAt: string
  isReachable: boolean
  httpStatusCode: number | null
  responseTimeMs: number
  errorMessage: string | null
}

type CheckPage = { items: Check[]; page: number; pageSize: number; total: number }

type Uptime = {
  windowHours: number
  bucketHours: number
  totalChecks: number
  successfulChecks: number
  uptimePercent: number | null
  buckets: Array<{ startUtc: string; total: number; successful: number }>
}

const periods = [
  { hours: 24, label: '24 hours' },
  { hours: 168, label: '7 days' },
  { hours: 720, label: '30 days' },
  { hours: 2160, label: '90 days' },
]

export function MonitorDetailPage() {
  const { id } = useParams()
  const location = useLocation()
  const [monitor, setMonitor] = useState<Monitor | null>(null)
  const [checks, setChecks] = useState<CheckPage | null>(null)
  const [uptime, setUptime] = useState<Uptime | null>(null)
  const [hours, setHours] = useState(24)
  const [page, setPage] = useState(1)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const backTo = location.pathname.startsWith('/platform') ? '/platform/monitors' : 'services'

  const loadMonitor = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const [monitorData, checkData] = await Promise.all([
        api<Monitor>(`/api/monitors/${id}`),
        api<CheckPage>(`/api/monitors/${id}/checks?page=${page}&pageSize=25`),
      ])
      setMonitor(monitorData)
      setChecks(checkData)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the monitor.')
    } finally {
      setLoading(false)
    }
  }, [id, page])

  const loadUptime = useCallback(async () => {
    try {
      setUptime(await api<Uptime>(`/api/monitors/${id}/uptime?hours=${hours}`))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load uptime.')
    }
  }, [id, hours])

  useEffect(() => {
    void loadMonitor()
  }, [loadMonitor])

  useEffect(() => {
    void loadUptime()
  }, [loadUptime])

  if (loading && !monitor) return <Spinner label="Loading monitor…" />
  if (error && !monitor) return <ErrorBox message={error} />

  return (
    <div>
      <Link
        to={location.pathname.startsWith('/platform') ? backTo : location.pathname.split('/').slice(0, -1).join('/')}
        className="text-sm text-slate-500 hover:text-slate-800"
      >
        ← Back
      </Link>
      <PageHeader
        title={monitor?.name ?? 'Monitor'}
        description={`${monitor?.serviceName ?? ''}${monitor?.organizationName ? ` · ${monitor.organizationName}` : ' · Platform-managed'}`}
        actions={monitor && <MonitorStatusBadge status={monitor.status} />}
      />
      {error && <div className="mb-4"><ErrorBox message={error} /></div>}

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Card>
          <p className="text-sm text-slate-500">Endpoint</p>
          <p className="mt-1 truncate font-mono text-sm" title={monitor?.url}>
            {monitor?.method} {monitor?.url}
          </p>
        </Card>
        <Card>
          <p className="text-sm text-slate-500">Last check</p>
          <p className="mt-1 text-sm font-medium">{formatRelative(monitor?.lastCheckedAt)}</p>
          <p className="text-xs text-slate-400">{formatDateTime(monitor?.lastCheckedAt)}</p>
        </Card>
        <Card>
          <p className="text-sm text-slate-500">Schedule</p>
          <p className="mt-1 text-sm font-medium">
            every {monitor ? formatInterval(monitor.checkIntervalSeconds) : '—'}
          </p>
          <p className="text-xs text-slate-400">
            timeout {monitor?.timeoutSeconds}s · expects HTTP {monitor?.expectedStatusCode}
          </p>
        </Card>
        <Card>
          <p className="text-sm text-slate-500">Thresholds</p>
          <p className="mt-1 text-sm font-medium">
            {monitor?.failureThreshold} failures → down
          </p>
          <p className="text-xs text-slate-400">
            {monitor?.recoveryThreshold} successes → recover · streak {monitor?.consecutiveFailures} failed /{' '}
            {monitor?.consecutiveSuccesses} ok
          </p>
        </Card>
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Card
          title="Uptime"
          className="lg:col-span-2"
          actions={
            <Select value={hours} onChange={(event) => setHours(Number(event.target.value))} aria-label="Uptime period">
              {periods.map((period) => (
                <option key={period.hours} value={period.hours}>
                  {period.label}
                </option>
              ))}
            </Select>
          }
        >
          <div className="mb-4 flex flex-wrap items-baseline gap-3">
            <p className="text-3xl font-semibold">{formatPercent(uptime?.uptimePercent)}</p>
            <p className="text-sm text-slate-500">
              {uptime ? `${uptime.successfulChecks} of ${uptime.totalChecks} checks succeeded` : ''}
            </p>
          </div>
          {uptime ? <UptimeBar buckets={uptime.buckets} bucketHours={uptime.bucketHours} /> : <Spinner />}
          <p className="mt-4 text-xs text-slate-500">
            Uptime is the percentage of successful checks in the selected window. A check counts as successful when the
            endpoint is reachable and returns the expected HTTP status.
          </p>
        </Card>

        <Card title="Configuration">
          <dl className="space-y-2 text-sm">
            <div className="flex justify-between gap-3">
              <dt className="text-slate-500">Status</dt>
              <dd>{monitor?.isEnabled ? <Badge label="Enabled" tone="ok" /> : <Badge label="Paused" tone="warn" />}</dd>
            </div>
            <div className="flex justify-between gap-3">
              <dt className="text-slate-500">Method</dt>
              <dd className="font-medium">{monitor?.method}</dd>
            </div>
            <div className="flex justify-between gap-3">
              <dt className="text-slate-500">Expected status</dt>
              <dd className="font-medium">{monitor?.expectedStatusCode}</dd>
            </div>
            <div className="flex justify-between gap-3">
              <dt className="text-slate-500">Timeout</dt>
              <dd className="font-medium">{monitor?.timeoutSeconds}s</dd>
            </div>
          </dl>
        </Card>
      </div>

      <Card title="Recent checks" className="mt-6">
        {!checks || checks.items.length === 0 ? (
          <EmptyState
            title="No checks yet"
            description="The monitoring worker records a result after the first scheduled check."
          />
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="text-xs text-slate-500 uppercase">
                  <tr>
                    <th className="py-2 pr-3 font-medium">Time</th>
                    <th className="py-2 pr-3 font-medium">Result</th>
                    <th className="py-2 pr-3 font-medium">HTTP</th>
                    <th className="py-2 pr-3 font-medium">Response</th>
                    <th className="py-2 font-medium">Error</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {checks.items.map((check) => (
                    <tr key={check.id}>
                      <td className="py-2 pr-3 whitespace-nowrap text-slate-600">{formatDateTime(check.checkedAt)}</td>
                      <td className="py-2 pr-3">
                        {check.isReachable ? <Badge label="Success" tone="ok" /> : <Badge label="Failed" tone="bad" />}
                      </td>
                      <td className="py-2 pr-3">{check.httpStatusCode ?? '—'}</td>
                      <td className="py-2 pr-3">{check.responseTimeMs} ms</td>
                      <td className="py-2 text-slate-500">{check.errorMessage ?? '—'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="mt-4 flex items-center justify-between text-sm">
              <p className="text-slate-500">
                Page {checks.page} · {checks.total} checks stored
              </p>
              <div className="flex gap-2">
                <Button variant="secondary" disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>
                  Previous
                </Button>
                <Button
                  variant="secondary"
                  disabled={page * checks.pageSize >= checks.total}
                  onClick={() => setPage((value) => value + 1)}
                >
                  Next
                </Button>
              </div>
            </div>
          </>
        )}
      </Card>
    </div>
  )
}
