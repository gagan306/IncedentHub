import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatInterval, formatRelative, formatDateTime } from '../../lib/format'
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Input,
  MonitorStatusBadge,
  PageHeader,
  Select,
  ServiceStatusBadge,
  Spinner,
  SuccessBox,
} from '../../components/ui'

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
  lastCheckedAt: string | null
}

type Service = {
  id: string
  name: string
  description: string | null
  groupName: string | null
  isPublic: boolean
  currentStatus: string
  organizationId: string | null
  organizationName: string | null
  monitors: Monitor[]
}

type OrganizationSummary = { id: string; name: string }

const emptyMonitorForm = {
  serviceId: '',
  name: '',
  url: '',
  method: 'GET',
  checkIntervalSeconds: 300,
  timeoutSeconds: 10,
  expectedStatusCode: 200,
  failureThreshold: 3,
  recoveryThreshold: 2,
  isEnabled: true,
}

export function PlatformMonitorsPage() {
  const [services, setServices] = useState<Service[]>([])
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [search, setSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('')

  const [serviceForm, setServiceForm] = useState({
    id: '',
    name: '',
    description: '',
    groupName: '',
    organizationId: '',
    isPublic: false,
  })
  const [monitorForm, setMonitorForm] = useState(emptyMonitorForm)
  const [monitorFormOpen, setMonitorFormOpen] = useState(false)
  const [editingMonitorId, setEditingMonitorId] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const [serviceList, organizationList] = await Promise.all([
        api<Service[]>('/api/platform/services'),
        api<OrganizationSummary[]>('/api/platform/organizations'),
      ])
      setServices(serviceList)
      setOrganizations(organizationList)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the endpoint inventory.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  const filteredServices = useMemo(() => {
    const term = search.trim().toLowerCase()
    return services
      .map((service) => ({
        ...service,
        monitors: service.monitors.filter((monitor) => {
          if (monitor.isArchived) return false
          if (statusFilter && monitor.status !== statusFilter) return false
          if (!term) return true
          return (
            service.name.toLowerCase().includes(term) ||
            monitor.name.toLowerCase().includes(term) ||
            monitor.url.toLowerCase().includes(term)
          )
        }),
      }))
      .filter((service) => {
        if (!term && !statusFilter) return true
        if (statusFilter) return service.monitors.length > 0
        return service.monitors.length > 0 || service.name.toLowerCase().includes(term)
      })
  }, [services, search, statusFilter])

  async function saveService(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    setSaving(true)
    try {
      const body = JSON.stringify({
        name: serviceForm.name,
        description: serviceForm.description || null,
        groupName: serviceForm.groupName || null,
        isPublic: serviceForm.isPublic,
        organizationId: serviceForm.organizationId || null,
      })
      if (serviceForm.id) {
        await api(`/api/platform/services/${serviceForm.id}`, { method: 'PUT', body })
        setNotice('Service updated.')
      } else {
        await api('/api/platform/services', { method: 'POST', body })
        setNotice('Service created.')
      }
      setServiceForm({ id: '', name: '', description: '', groupName: '', organizationId: '', isPublic: false })
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the service.')
    } finally {
      setSaving(false)
    }
  }

  function editService(service: Service) {
    setServiceForm({
      id: service.id,
      name: service.name,
      description: service.description ?? '',
      groupName: service.groupName ?? '',
      organizationId: service.organizationId ?? '',
      isPublic: service.isPublic,
    })
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }

  async function deleteService(service: Service) {
    if (!window.confirm(`Delete ${service.name}? Monitors without check history are deleted too.`)) return
    setError('')
    setNotice('')
    try {
      await api(`/api/platform/services/${service.id}`, { method: 'DELETE' })
      setNotice('Service deleted.')
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not delete the service.')
    }
  }

  function openMonitorForm(serviceId: string, monitor?: Monitor) {
    setMonitorFormOpen(true)
    setError('')
    if (monitor) {
      setEditingMonitorId(monitor.id)
      setMonitorForm({
        serviceId,
        name: monitor.name,
        url: monitor.url,
        method: monitor.method,
        checkIntervalSeconds: monitor.checkIntervalSeconds,
        timeoutSeconds: monitor.timeoutSeconds,
        expectedStatusCode: monitor.expectedStatusCode,
        failureThreshold: monitor.failureThreshold,
        recoveryThreshold: monitor.recoveryThreshold,
        isEnabled: monitor.isEnabled,
      })
    } else {
      setEditingMonitorId(null)
      setMonitorForm({ ...emptyMonitorForm, serviceId })
    }
  }

  async function saveMonitor(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    setSaving(true)
    try {
      const body = JSON.stringify({
        ...monitorForm,
        method: monitorForm.method,
        checkIntervalSeconds: Number(monitorForm.checkIntervalSeconds),
        timeoutSeconds: Number(monitorForm.timeoutSeconds),
        expectedStatusCode: Number(monitorForm.expectedStatusCode),
        failureThreshold: Number(monitorForm.failureThreshold),
        recoveryThreshold: Number(monitorForm.recoveryThreshold),
      })
      if (editingMonitorId) {
        await api(`/api/platform/monitors/${editingMonitorId}`, { method: 'PUT', body })
        setNotice('Monitor updated.')
      } else {
        await api('/api/platform/monitors', { method: 'POST', body })
        setNotice('Monitor created.')
      }
      setMonitorFormOpen(false)
      setEditingMonitorId(null)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the monitor.')
    } finally {
      setSaving(false)
    }
  }

  async function monitorAction(id: string, action: 'pause' | 'resume' | 'archive') {
    setError('')
    setNotice('')
    try {
      await api(`/api/platform/monitors/${id}/${action}`, { method: 'POST' })
      setNotice(`Monitor ${action === 'archive' ? 'archived' : action === 'pause' ? 'paused' : 'resumed'}.`)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not update the monitor.')
    }
  }

  if (loading) return <Spinner label="Loading endpoint inventory…" />

  return (
    <div>
      <PageHeader
        title="Endpoint inventory"
        description="Services and monitors across the whole platform."
      />

      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <div className="grid gap-6 lg:grid-cols-3">
        <div className="space-y-6 lg:col-span-2">
          <Card
            title="Services and monitors"
            actions={
              <div className="flex flex-wrap gap-2">
                <Input
                  placeholder="Search name or URL"
                  value={search}
                  onChange={(event) => setSearch(event.target.value)}
                  className="w-48"
                  aria-label="Search services and monitors"
                />
                <Select
                  value={statusFilter}
                  onChange={(event) => setStatusFilter(event.target.value)}
                  aria-label="Filter by monitor status"
                  className="w-40"
                >
                  <option value="">All statuses</option>
                  <option value="Up">Up</option>
                  <option value="Down">Down</option>
                  <option value="Unknown">Not checked</option>
                </Select>
              </div>
            }
          >
            {filteredServices.length === 0 ? (
              <EmptyState
                title={services.length === 0 ? 'No services yet' : 'No matches'}
                description={
                  services.length === 0
                    ? 'Create a service on the right, then add a monitor to it.'
                    : 'Try a different search or status filter.'
                }
              />
            ) : (
              <div className="space-y-4">
                {filteredServices.map((service) => (
                  <div key={service.id} className="rounded-lg border border-slate-200">
                    <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-4 py-3">
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <p className="font-medium text-slate-900">{service.name}</p>
                          <ServiceStatusBadge status={service.currentStatus} />
                          {service.organizationName ? (
                            <Badge label={service.organizationName} tone="info" />
                          ) : (
                            <Badge label="Platform-managed" tone="neutral" />
                          )}
                          {service.isPublic && <Badge label="Public" tone="ok" />}
                        </div>
                        <p className="mt-0.5 text-xs text-slate-500">
                          {service.groupName ? `${service.groupName} · ` : ''}
                          {service.description || 'No description'}
                        </p>
                      </div>
                      <div className="flex gap-2">
                        <Button variant="secondary" onClick={() => openMonitorForm(service.id)}>
                          Add monitor
                        </Button>
                        <Button variant="ghost" onClick={() => editService(service)}>
                          Edit
                        </Button>
                        <Button variant="ghost" onClick={() => void deleteService(service)}>
                          Delete
                        </Button>
                      </div>
                    </div>
                    {service.monitors.filter((monitor) => !monitor.isArchived).length === 0 ? (
                      <p className="px-4 py-3 text-sm text-slate-500">No monitors in this service yet.</p>
                    ) : (
                      <ul className="divide-y divide-slate-100">
                        {service.monitors
                          .filter((monitor) => !monitor.isArchived)
                          .map((monitor) => (
                            <li key={monitor.id} className="flex flex-wrap items-center justify-between gap-2 px-4 py-3">
                              <div className="min-w-0">
                                <div className="flex flex-wrap items-center gap-2">
                                  <Link
                                    to={`/platform/monitors/${monitor.id}`}
                                    className="font-medium text-slate-900 hover:underline"
                                  >
                                    {monitor.name}
                                  </Link>
                                  <MonitorStatusBadge status={monitor.status} />
                                  {!monitor.isEnabled && <Badge label="Paused" tone="warn" />}
                                </div>
                                <p className="truncate text-xs text-slate-500">
                                  {monitor.method} {monitor.url} · every {formatInterval(monitor.checkIntervalSeconds)} ·
                                  last check {formatRelative(monitor.lastCheckedAt)}
                                </p>
                              </div>
                              <div className="flex gap-1">
                                <Button variant="ghost" onClick={() => openMonitorForm(service.id, monitor)}>
                                  Edit
                                </Button>
                                <Button
                                  variant="ghost"
                                  onClick={() => void monitorAction(monitor.id, monitor.isEnabled ? 'pause' : 'resume')}
                                >
                                  {monitor.isEnabled ? 'Pause' : 'Resume'}
                                </Button>
                                <Button variant="ghost" onClick={() => void monitorAction(monitor.id, 'archive')}>
                                  Archive
                                </Button>
                              </div>
                            </li>
                          ))}
                      </ul>
                    )}
                  </div>
                ))}
              </div>
            )}
          </Card>
        </div>

        <div className="space-y-6">
          <Card title={serviceForm.id ? 'Edit service' : 'New service'}>
            <form onSubmit={saveService} className="space-y-3">
              <Field label="Name">
                <Input
                  required
                  value={serviceForm.name}
                  onChange={(event) => setServiceForm({ ...serviceForm, name: event.target.value })}
                />
              </Field>
              <Field label="Description">
                <Input
                  value={serviceForm.description}
                  onChange={(event) => setServiceForm({ ...serviceForm, description: event.target.value })}
                />
              </Field>
              <Field label="Group" hint="For example: API, Website, Payments.">
                <Input
                  value={serviceForm.groupName}
                  onChange={(event) => setServiceForm({ ...serviceForm, groupName: event.target.value })}
                />
              </Field>
              <Field label="Owner organization" hint="Leave empty for platform-managed.">
                <Select
                  value={serviceForm.organizationId}
                  onChange={(event) => setServiceForm({ ...serviceForm, organizationId: event.target.value })}
                >
                  <option value="">Platform-managed</option>
                  {organizations.map((organization) => (
                    <option key={organization.id} value={organization.id}>
                      {organization.name}
                    </option>
                  ))}
                </Select>
              </Field>
              <label className="flex items-center gap-2 text-sm text-slate-700">
                <input
                  type="checkbox"
                  checked={serviceForm.isPublic}
                  onChange={(event) => setServiceForm({ ...serviceForm, isPublic: event.target.checked })}
                />
                Visible on public status pages
              </label>
              <div className="flex gap-2">
                <Button type="submit" disabled={saving}>
                  {serviceForm.id ? 'Save service' : 'Create service'}
                </Button>
                {serviceForm.id && (
                  <Button
                    type="button"
                    variant="secondary"
                    onClick={() =>
                      setServiceForm({ id: '', name: '', description: '', groupName: '', organizationId: '', isPublic: false })
                    }
                  >
                    Cancel
                  </Button>
                )}
              </div>
            </form>
          </Card>

          {monitorFormOpen && (
            <Card
              title={editingMonitorId ? 'Edit monitor' : 'New monitor'}
              actions={
                <Button
                  variant="ghost"
                  onClick={() => {
                    setMonitorFormOpen(false)
                    setEditingMonitorId(null)
                  }}
                >
                  Close
                </Button>
              }
            >
              <form onSubmit={saveMonitor} className="space-y-3">
                <Field label="Service">
                  <Select
                    required
                    value={monitorForm.serviceId}
                    onChange={(event) => setMonitorForm({ ...monitorForm, serviceId: event.target.value })}
                  >
                    {services.map((service) => (
                      <option key={service.id} value={service.id}>
                        {service.name}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Field label="Monitor name">
                  <Input
                    required
                    value={monitorForm.name}
                    onChange={(event) => setMonitorForm({ ...monitorForm, name: event.target.value })}
                  />
                </Field>
                <Field label="URL" hint="Only http/https on allowed ports. Private addresses are blocked.">
                  <Input
                    required
                    type="url"
                    placeholder="https://example.com/health"
                    value={monitorForm.url}
                    onChange={(event) => setMonitorForm({ ...monitorForm, url: event.target.value })}
                  />
                </Field>
                <div className="grid grid-cols-2 gap-3">
                  <Field label="Method">
                    <Select
                      value={monitorForm.method}
                      onChange={(event) => setMonitorForm({ ...monitorForm, method: event.target.value })}
                    >
                      <option value="GET">GET</option>
                      <option value="HEAD">HEAD</option>
                    </Select>
                  </Field>
                  <Field label="Expected status">
                    <Input
                      type="number"
                      value={monitorForm.expectedStatusCode}
                      onChange={(event) =>
                        setMonitorForm({ ...monitorForm, expectedStatusCode: Number(event.target.value) })
                      }
                    />
                  </Field>
                  <Field label="Interval (seconds)">
                    <Input
                      type="number"
                      value={monitorForm.checkIntervalSeconds}
                      onChange={(event) =>
                        setMonitorForm({ ...monitorForm, checkIntervalSeconds: Number(event.target.value) })
                      }
                    />
                  </Field>
                  <Field label="Timeout (seconds)">
                    <Input
                      type="number"
                      value={monitorForm.timeoutSeconds}
                      onChange={(event) => setMonitorForm({ ...monitorForm, timeoutSeconds: Number(event.target.value) })}
                    />
                  </Field>
                  <Field label="Failure threshold">
                    <Input
                      type="number"
                      value={monitorForm.failureThreshold}
                      onChange={(event) =>
                        setMonitorForm({ ...monitorForm, failureThreshold: Number(event.target.value) })
                      }
                    />
                  </Field>
                  <Field label="Recovery threshold">
                    <Input
                      type="number"
                      value={monitorForm.recoveryThreshold}
                      onChange={(event) =>
                        setMonitorForm({ ...monitorForm, recoveryThreshold: Number(event.target.value) })
                      }
                    />
                  </Field>
                </div>
                <label className="flex items-center gap-2 text-sm text-slate-700">
                  <input
                    type="checkbox"
                    checked={monitorForm.isEnabled}
                    onChange={(event) => setMonitorForm({ ...monitorForm, isEnabled: event.target.checked })}
                  />
                  Monitor is enabled
                </label>
                <Button type="submit" disabled={saving}>
                  {editingMonitorId ? 'Save monitor' : 'Create monitor'}
                </Button>
                {editingMonitorId && (
                  <p className="text-xs text-slate-500">
                    Last check: {formatDateTime(services.flatMap((s) => s.monitors).find((m) => m.id === editingMonitorId)?.lastCheckedAt)}
                  </p>
                )}
              </form>
            </Card>
          )}
        </div>
      </div>
    </div>
  )
}
