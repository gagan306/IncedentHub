import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatDateTime } from '../../lib/format'
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Input,
  PageHeader,
  Spinner,
  SuccessBox,
} from '../../components/ui'

type OrganizationSummary = {
  id: string
  name: string
  slug: string
  memberCount: number
  serviceCount: number
  createdAt: string
}

type WorkerStatus = {
  worker: string
  enabledMonitors: number
  checksLastHour: number
  failedLastHour: number
  lastCheckAt: string | null
}

type Settings = {
  minCheckIntervalSeconds: number
  maxCheckIntervalSeconds: number
  minTimeoutSeconds: number
  maxTimeoutSeconds: number
  updatedAt: string
}

type AuditEntry = {
  id: string
  action: string
  resourceType: string
  description: string | null
  createdAt: string
  actorEmail: string | null
}

type EmailNotification = {
  id: string
  recipientEmail: string
  subject: string
  status: string
  attempts: number
  lastError: string | null
  createdAt: string
  sentAt: string | null
}

export function PlatformDashboardPage() {
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [worker, setWorker] = useState<WorkerStatus | null>(null)
  const [settings, setSettings] = useState<Settings | null>(null)
  const [audit, setAudit] = useState<AuditEntry[]>([])
  const [notifications, setNotifications] = useState<EmailNotification[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const [orgName, setOrgName] = useState('')
  const [orgSlug, setOrgSlug] = useState('')
  const [ownerEmail, setOwnerEmail] = useState('')
  const [creating, setCreating] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const [orgs, workerStatus, platformSettings, auditEntries, emailNotifications] = await Promise.all([
        api<OrganizationSummary[]>('/api/platform/organizations'),
        api<WorkerStatus>('/api/platform/worker-status'),
        api<Settings>('/api/platform/settings'),
        api<AuditEntry[]>('/api/platform/audit'),
        api<EmailNotification[]>('/api/platform/notifications'),
      ])
      setOrganizations(orgs)
      setWorker(workerStatus)
      setSettings(platformSettings)
      setAudit(auditEntries)
      setNotifications(emailNotifications)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the platform console.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  async function createOrganization(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    setCreating(true)
    try {
      await api('/api/platform/organizations', {
        method: 'POST',
        body: JSON.stringify({ name: orgName, slug: orgSlug || null, ownerEmail: ownerEmail || null }),
      })
      setOrgName('')
      setOrgSlug('')
      setOwnerEmail('')
      setNotice('Organization created.')
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not create the organization.')
    } finally {
      setCreating(false)
    }
  }

  async function saveSettings(event: FormEvent) {
    event.preventDefault()
    if (!settings) return
    setError('')
    setNotice('')
    try {
      await api('/api/platform/settings', {
        method: 'PUT',
        body: JSON.stringify({
          minCheckIntervalSeconds: settings.minCheckIntervalSeconds,
          maxCheckIntervalSeconds: settings.maxCheckIntervalSeconds,
          minTimeoutSeconds: settings.minTimeoutSeconds,
          maxTimeoutSeconds: settings.maxTimeoutSeconds,
        }),
      })
      setNotice('Monitoring limits saved.')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the settings.')
    }
  }

  if (loading) return <Spinner label="Loading platform console…" />

  return (
    <div>
      <PageHeader
        title="Platform overview"
        description="All organizations, monitoring health and platform-wide limits."
      />

      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <div className="grid gap-4 sm:grid-cols-3">
        <Card>
          <p className="text-sm text-slate-500">Organizations</p>
          <p className="mt-1 text-3xl font-semibold">{organizations.length}</p>
        </Card>
        <Card>
          <p className="text-sm text-slate-500">Enabled monitors</p>
          <p className="mt-1 text-3xl font-semibold">{worker?.enabledMonitors ?? 0}</p>
          <p className="mt-1 text-xs text-slate-500">{worker?.worker}</p>
        </Card>
        <Card>
          <p className="text-sm text-slate-500">Checks in the last hour</p>
          <p className="mt-1 text-3xl font-semibold">{worker?.checksLastHour ?? 0}</p>
          <p className="mt-1 text-xs text-slate-500">
            {worker?.failedLastHour ?? 0} failed · last check {formatDateTime(worker?.lastCheckAt)}
          </p>
        </Card>
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-2">
        <Card title="Organizations" description="Every organization on this installation.">
          {organizations.length === 0 ? (
            <EmptyState title="No organizations yet" description="Create the first one below." />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="text-xs text-slate-500 uppercase">
                  <tr>
                    <th className="py-2 pr-3 font-medium">Name</th>
                    <th className="py-2 pr-3 font-medium">Members</th>
                    <th className="py-2 pr-3 font-medium">Services</th>
                    <th className="py-2 font-medium">Workspace</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {organizations.map((organization) => (
                    <tr key={organization.id}>
                      <td className="py-2 pr-3">
                        <p className="font-medium text-slate-900">{organization.name}</p>
                        <p className="text-xs text-slate-500">/{organization.slug}</p>
                      </td>
                      <td className="py-2 pr-3">{organization.memberCount}</td>
                      <td className="py-2 pr-3">{organization.serviceCount}</td>
                      <td className="py-2">
                        <Link to={`/org/${organization.id}`} className="text-sm font-medium text-slate-700 underline">
                          Open
                        </Link>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          <form onSubmit={createOrganization} className="mt-5 space-y-3 border-t border-slate-100 pt-5">
            <p className="text-sm font-medium text-slate-700">Create organization</p>
            <div className="grid gap-3 sm:grid-cols-2">
              <Field label="Name">
                <Input required minLength={2} value={orgName} onChange={(event) => setOrgName(event.target.value)} />
              </Field>
              <Field label="Slug" hint="Optional. Used for public links.">
                <Input value={orgSlug} onChange={(event) => setOrgSlug(event.target.value)} />
              </Field>
            </div>
            <Field label="Owner email" hint="Optional. Must be an existing user account.">
              <Input type="email" value={ownerEmail} onChange={(event) => setOwnerEmail(event.target.value)} />
            </Field>
            <Button type="submit" disabled={creating}>
              {creating ? 'Creating…' : 'Create organization'}
            </Button>
          </form>
        </Card>

        <div className="space-y-6">
          <Card title="Monitoring limits" description="Safe platform-wide ranges for every monitor.">
            {settings && (
              <form onSubmit={saveSettings} className="space-y-3">
                <div className="grid gap-3 sm:grid-cols-2">
                  <Field label="Min check interval (s)">
                    <Input
                      type="number"
                      min={10}
                      value={settings.minCheckIntervalSeconds}
                      onChange={(event) =>
                        setSettings({ ...settings, minCheckIntervalSeconds: Number(event.target.value) })
                      }
                    />
                  </Field>
                  <Field label="Max check interval (s)">
                    <Input
                      type="number"
                      value={settings.maxCheckIntervalSeconds}
                      onChange={(event) =>
                        setSettings({ ...settings, maxCheckIntervalSeconds: Number(event.target.value) })
                      }
                    />
                  </Field>
                  <Field label="Min timeout (s)">
                    <Input
                      type="number"
                      value={settings.minTimeoutSeconds}
                      onChange={(event) => setSettings({ ...settings, minTimeoutSeconds: Number(event.target.value) })}
                    />
                  </Field>
                  <Field label="Max timeout (s)">
                    <Input
                      type="number"
                      value={settings.maxTimeoutSeconds}
                      onChange={(event) => setSettings({ ...settings, maxTimeoutSeconds: Number(event.target.value) })}
                    />
                  </Field>
                </div>
                <Button type="submit">Save limits</Button>
              </form>
            )}
          </Card>

          <Card title="Recent platform activity">
            {audit.length === 0 ? (
              <EmptyState title="No activity recorded yet" />
            ) : (
              <ul className="divide-y divide-slate-100 text-sm">
                {audit.slice(0, 10).map((entry) => (
                  <li key={entry.id} className="flex items-start justify-between gap-3 py-2">
                    <div>
                      <p className="font-medium text-slate-800">{entry.action}</p>
                      <p className="text-xs text-slate-500">
                        {entry.description ?? entry.resourceType}
                        {entry.actorEmail ? ` · ${entry.actorEmail}` : ''}
                      </p>
                    </div>
                    <span className="shrink-0 text-xs text-slate-400">{formatDateTime(entry.createdAt)}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>

          <Card
            title="Email notifications"
            description="Delivery attempts recorded by the background sender."
          >
            {notifications.length === 0 ? (
              <EmptyState title="No notifications sent yet" />
            ) : (
              <ul className="divide-y divide-slate-100 text-sm">
                {notifications.slice(0, 10).map((notification) => (
                  <li key={notification.id} className="py-2">
                    <div className="flex items-center justify-between gap-2">
                      <p className="truncate font-medium text-slate-800">{notification.subject}</p>
                      <Badge
                        label={notification.status}
                        tone={
                          notification.status === 'Sent' ? 'ok' : notification.status === 'Failed' ? 'bad' : 'warn'
                        }
                      />
                    </div>
                    <p className="text-xs text-slate-500">
                      {notification.recipientEmail} · attempts {notification.attempts} ·{' '}
                      {formatDateTime(notification.createdAt)}
                      {notification.lastError ? ` · ${notification.lastError}` : ''}
                    </p>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>
      </div>
    </div>
  )
}
