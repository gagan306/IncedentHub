import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatDateTime } from '../../lib/format'
import { useRealtime } from '../../lib/realtime'
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Input,
  PageHeader,
  Select,
  Spinner,
  SuccessBox,
} from '../../components/ui'

type IncidentListItem = {
  id: string
  title: string
  severity: string
  status: string
  startedAt: string
  resolvedAt: string | null
  commanderName: string | null
  services: string[]
}

type Page = { items: IncidentListItem[]; page: number; pageSize: number; total: number }
type Member = { id: string; displayName: string; email: string; role: string }
type Service = { id: string; name: string }

export function IncidentsPage() {
  const { orgId } = useParams()
  const [data, setData] = useState<Page | null>(null)
  const [members, setMembers] = useState<Member[]>([])
  const [services, setServices] = useState<Service[]>([])
  const [status, setStatus] = useState('')
  const [severity, setSeverity] = useState('')
  const [page, setPage] = useState(1)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const [form, setForm] = useState({
    title: '',
    description: '',
    severity: 'Minor',
    commanderUserId: '',
    serviceIds: [] as string[],
  })
  const [submitting, setSubmitting] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const query = new URLSearchParams({ organizationId: orgId ?? '', page: String(page) })
      if (status) query.set('status', status)
      if (severity) query.set('severity', severity)
      setData(await api<Page>(`/api/incidents?${query.toString()}`))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load incidents.')
    } finally {
      setLoading(false)
    }
  }, [orgId, page, status, severity])

  useEffect(() => {
    void load()
  }, [load])

  const live = useRealtime(orgId, {
    onIncidentChanged: () => {
      void load()
    },
  })

  useEffect(() => {
    let cancelled = false
    Promise.all([
      api<Member[]>(`/api/organizations/${orgId}/members`),
      api<Service[]>(`/api/organizations/${orgId}/services`),
    ])
      .then(([memberList, serviceList]) => {
        if (cancelled) return
        setMembers(memberList)
        setServices(serviceList)
      })
      .catch(() => {
        // The list above already shows an error if access fails.
      })
    return () => {
      cancelled = true
    }
  }, [orgId])

  async function createIncident(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    setSubmitting(true)
    try {
      await api('/api/incidents', {
        method: 'POST',
        body: JSON.stringify({
          organizationId: orgId,
          title: form.title,
          description: form.description,
          severity: form.severity,
          commanderUserId: form.commanderUserId || null,
          serviceIds: form.serviceIds,
        }),
      })
      setNotice('Incident created.')
      setForm({ title: '', description: '', severity: 'Minor', commanderUserId: '', serviceIds: [] })
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not create the incident.')
    } finally {
      setSubmitting(false)
    }
  }

  function toggleService(id: string) {
    setForm((current) => ({
      ...current,
      serviceIds: current.serviceIds.includes(id)
        ? current.serviceIds.filter((value) => value !== id)
        : [...current.serviceIds, id],
    }))
  }

  return (
    <div>
      <PageHeader
        title="Incidents"
        description="Reported problems, their status and history."
        actions={<Badge label={live ? 'Live updates on' : 'Live updates offline'} tone={live ? 'ok' : 'neutral'} />}
      />
      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <div className="grid gap-6 lg:grid-cols-3">
        <div className="lg:col-span-2">
          <Card
            title="Incident list"
            actions={
              <div className="flex gap-2">
                <Select
                  value={status}
                  aria-label="Filter by status"
                  onChange={(event) => {
                    setPage(1)
                    setStatus(event.target.value)
                  }}
                >
                  <option value="">All statuses</option>
                  {['Reported', 'Investigating', 'Identified', 'Monitoring', 'Resolved'].map((value) => (
                    <option key={value} value={value}>{value}</option>
                  ))}
                </Select>
                <Select
                  value={severity}
                  aria-label="Filter by severity"
                  onChange={(event) => {
                    setPage(1)
                    setSeverity(event.target.value)
                  }}
                >
                  <option value="">All severities</option>
                  {['Minor', 'Major', 'Critical'].map((value) => (
                    <option key={value} value={value}>{value}</option>
                  ))}
                </Select>
              </div>
            }
          >
            {loading && !data ? (
              <Spinner />
            ) : !data || data.items.length === 0 ? (
              <EmptyState title="No incidents" description="Create one on the right when something breaks." />
            ) : (
              <>
                <ul className="divide-y divide-slate-100">
                  {data.items.map((incident) => (
                    <li key={incident.id} className="py-3">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div className="min-w-0">
                          <div className="flex flex-wrap items-center gap-2">
                            <Link
                              to={`/org/${orgId}/incidents/${incident.id}`}
                              className="font-medium text-slate-900 hover:underline"
                            >
                              {incident.title}
                            </Link>
                            <Badge
                              label={incident.severity}
                              tone={incident.severity === 'Critical' ? 'bad' : incident.severity === 'Major' ? 'warn' : 'neutral'}
                            />
                            <Badge
                              label={incident.status}
                              tone={incident.status === 'Resolved' ? 'ok' : incident.status === 'Reported' ? 'warn' : 'info'}
                            />
                          </div>
                          <p className="mt-0.5 text-xs text-slate-500">
                            Started {formatDateTime(incident.startedAt)}
                            {incident.resolvedAt ? ` · resolved ${formatDateTime(incident.resolvedAt)}` : ''}
                            {incident.commanderName ? ` · commander ${incident.commanderName}` : ''}
                          </p>
                          {incident.services.length > 0 && (
                            <p className="mt-0.5 text-xs text-slate-500">
                              Affected: {incident.services.join(', ')}
                            </p>
                          )}
                        </div>
                      </div>
                    </li>
                  ))}
                </ul>
                <div className="mt-4 flex items-center justify-between text-sm">
                  <p className="text-slate-500">{data.total} incidents</p>
                  <div className="flex gap-2">
                    <Button variant="secondary" disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>
                      Previous
                    </Button>
                    <Button
                      variant="secondary"
                      disabled={page * data.pageSize >= data.total}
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

        <Card title="Report an incident">
          <form onSubmit={createIncident} className="space-y-3">
            <Field label="Title">
              <Input
                required
                minLength={3}
                maxLength={200}
                value={form.title}
                onChange={(event) => setForm({ ...form, title: event.target.value })}
              />
            </Field>
            <Field label="Description">
              <textarea
                required
                rows={4}
                className="block w-full rounded-lg border-0 bg-white px-3 py-2 text-sm ring-1 ring-inset ring-slate-300 focus:ring-2 focus:ring-slate-900"
                value={form.description}
                onChange={(event) => setForm({ ...form, description: event.target.value })}
              />
            </Field>
            <Field label="Severity">
              <Select
                value={form.severity}
                onChange={(event) => setForm({ ...form, severity: event.target.value })}
              >
                {['Minor', 'Major', 'Critical'].map((value) => (
                  <option key={value} value={value}>{value}</option>
                ))}
              </Select>
            </Field>
            <Field label="Incident commander" hint="Optional. Must be an organization member.">
              <Select
                value={form.commanderUserId}
                onChange={(event) => setForm({ ...form, commanderUserId: event.target.value })}
              >
                <option value="">Unassigned</option>
                {members.map((member) => (
                  <option key={member.id} value={member.id}>
                    {member.displayName} ({member.role})
                  </option>
                ))}
              </Select>
            </Field>
            <fieldset>
              <legend className="mb-1.5 text-sm font-medium text-slate-700">Affected services</legend>
              {services.length === 0 ? (
                <p className="text-xs text-slate-500">No services assigned to this organization.</p>
              ) : (
                <div className="space-y-1">
                  {services.map((service) => (
                    <label key={service.id} className="flex items-center gap-2 text-sm text-slate-700">
                      <input
                        type="checkbox"
                        checked={form.serviceIds.includes(service.id)}
                        onChange={() => toggleService(service.id)}
                      />
                      {service.name}
                    </label>
                  ))}
                </div>
              )}
            </fieldset>
            <Button type="submit" disabled={submitting}>
              {submitting ? 'Creating…' : 'Create incident'}
            </Button>
          </form>
        </Card>
      </div>
    </div>
  )
}
