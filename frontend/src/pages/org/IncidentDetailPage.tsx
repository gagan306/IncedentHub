import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatDateTime } from '../../lib/format'
import { useRealtime } from '../../lib/realtime'
import {
  Badge,
  Button,
  Card,
  ErrorBox,
  Field,
  PageHeader,
  Select,
  Spinner,
  SuccessBox,
} from '../../components/ui'

type Incident = {
  id: string
  organizationId: string
  organizationName: string | null
  title: string
  description: string
  severity: string
  status: string
  commanderUserId: string | null
  commanderName: string | null
  startedAt: string
  resolvedAt: string | null
  createdAt: string
  updatedAt: string
  services: Array<{ serviceId: string; name: string }>
  updates: Array<{ id: string; message: string; visibility: string; createdAt: string; authorName: string | null }>
}

type TimelineEntry = {
  id: string
  eventType: string
  description: string
  createdAt: string
  actorName: string | null
}

type Member = { id: string; displayName: string; email: string; role: string }

const flow = ['Reported', 'Investigating', 'Identified', 'Monitoring', 'Resolved']

export function IncidentDetailPage() {
  const { orgId, id } = useParams()
  const [incident, setIncident] = useState<Incident | null>(null)
  const [timeline, setTimeline] = useState<TimelineEntry[]>([])
  const [members, setMembers] = useState<Member[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [nextStatus, setNextStatus] = useState('')
  const [commander, setCommander] = useState('')
  const [update, setUpdate] = useState({ message: '', visibility: 'Internal' })
  const [busy, setBusy] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const [incidentData, timelineData, memberData] = await Promise.all([
        api<Incident>(`/api/incidents/${id}`),
        api<TimelineEntry[]>(`/api/incidents/${id}/timeline`),
        api<Member[]>(`/api/organizations/${orgId}/members`),
      ])
      setIncident(incidentData)
      setTimeline(timelineData)
      setMembers(memberData)
      setNextStatus(incidentData.status)
      setCommander(incidentData.commanderUserId ?? '')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the incident.')
    } finally {
      setLoading(false)
    }
  }, [id, orgId])

  useEffect(() => {
    void load()
  }, [load])

  const live = useRealtime(orgId, {
    onIncidentChanged: (payload) => {
      if (payload.incidentId === id) void load()
    },
  })

  async function run(action: () => Promise<void>, message: string) {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await action()
      setNotice(message)
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'The action failed.')
    } finally {
      setBusy(false)
    }
  }

  async function addUpdate(event: FormEvent) {
    event.preventDefault()
    await run(async () => {
      await api(`/api/incidents/${id}/updates`, {
        method: 'POST',
        body: JSON.stringify(update),
      })
      setUpdate({ message: '', visibility: 'Internal' })
    }, 'Update added.')
  }

  if (loading && !incident) return <Spinner label="Loading incident…" />
  if (!incident) return <ErrorBox message={error || 'Incident not found.'} />

  const currentIndex = flow.indexOf(incident.status)

  return (
    <div>
      <Link to={`/org/${orgId}/incidents`} className="text-sm text-slate-500 hover:text-slate-800">
        ← All incidents
      </Link>
      <PageHeader
        title={incident.title}
        description={`${incident.organizationName ?? ''} · started ${formatDateTime(incident.startedAt)}`}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Badge label={live ? 'Live' : 'Live offline'} tone={live ? 'ok' : 'neutral'} />
            <Badge
              label={incident.severity}
              tone={incident.severity === 'Critical' ? 'bad' : incident.severity === 'Major' ? 'warn' : 'neutral'}
            />
            <Badge
              label={incident.status}
              tone={incident.status === 'Resolved' ? 'ok' : incident.status === 'Reported' ? 'warn' : 'info'}
            />
          </div>
        }
      />

      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <Card title="Status flow">
        <ol className="flex flex-wrap gap-2">
          {flow.map((step, index) => (
            <li key={step} className="flex items-center gap-2">
              <span
                className={
                  index === currentIndex
                    ? 'rounded-full bg-slate-900 px-3 py-1 text-sm font-medium text-white'
                    : index < currentIndex
                      ? 'rounded-full bg-emerald-50 px-3 py-1 text-sm text-emerald-700'
                      : 'rounded-full bg-slate-100 px-3 py-1 text-sm text-slate-500'
                }
              >
                {step}
              </span>
              {index < flow.length - 1 && <span className="text-slate-300">→</span>}
            </li>
          ))}
        </ol>
        <div className="mt-4 flex flex-wrap items-end gap-2">
          <Field label="Change status">
            <Select value={nextStatus} onChange={(event) => setNextStatus(event.target.value)}>
              {flow.map((step) => (
                <option key={step} value={step}>{step}</option>
              ))}
            </Select>
          </Field>
          <Button
            disabled={busy || nextStatus === incident.status}
            onClick={() =>
              void run(async () => {
                await api(`/api/incidents/${id}/status`, {
                  method: 'PATCH',
                  body: JSON.stringify({ status: nextStatus }),
                })
              }, 'Status changed.')
            }
          >
            Save status
          </Button>
        </div>
      </Card>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <div className="space-y-6 lg:col-span-2">
          <Card title="Details">
            <p className="text-sm whitespace-pre-wrap text-slate-700">{incident.description}</p>
            <dl className="mt-4 grid gap-3 text-sm sm:grid-cols-2">
              <div>
                <dt className="text-slate-500">Affected services</dt>
                <dd className="font-medium">
                  {incident.services.length === 0 ? 'None' : incident.services.map((service) => service.name).join(', ')}
                </dd>
              </div>
              <div>
                <dt className="text-slate-500">Resolved</dt>
                <dd className="font-medium">{incident.resolvedAt ? formatDateTime(incident.resolvedAt) : 'Not yet'}</dd>
              </div>
            </dl>
          </Card>

          <Card title="Updates" description="Internal notes stay private; public updates can appear on the status page.">
            <form onSubmit={addUpdate} className="mb-4 space-y-3 border-b border-slate-100 pb-4">
              <Field label="Message">
                <textarea
                  required
                  rows={3}
                  maxLength={5000}
                  className="block w-full rounded-lg border-0 bg-white px-3 py-2 text-sm ring-1 ring-inset ring-slate-300 focus:ring-2 focus:ring-slate-900"
                  value={update.message}
                  onChange={(event) => setUpdate({ ...update, message: event.target.value })}
                />
              </Field>
              <div className="flex flex-wrap items-center gap-4 text-sm">
                <label className="flex items-center gap-2">
                  <input
                    type="radio"
                    name="visibility"
                    checked={update.visibility === 'Internal'}
                    onChange={() => setUpdate({ ...update, visibility: 'Internal' })}
                  />
                  Internal note
                </label>
                <label className="flex items-center gap-2">
                  <input
                    type="radio"
                    name="visibility"
                    checked={update.visibility === 'Public'}
                    onChange={() => setUpdate({ ...update, visibility: 'Public' })}
                  />
                  Public update
                </label>
                <Button type="submit" disabled={busy}>{busy ? 'Saving…' : 'Add update'}</Button>
              </div>
            </form>

            {incident.updates.length === 0 ? (
              <p className="text-sm text-slate-500">No updates yet.</p>
            ) : (
              <ul className="space-y-3">
                {incident.updates.map((entry) => (
                  <li key={entry.id} className="rounded-lg bg-slate-50 p-3">
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge
                        label={entry.visibility}
                        tone={entry.visibility === 'Public' ? 'info' : 'neutral'}
                      />
                      <span className="text-xs text-slate-500">
                        {entry.authorName ?? 'System'} · {formatDateTime(entry.createdAt)}
                      </span>
                    </div>
                    <p className="mt-1 text-sm whitespace-pre-wrap text-slate-700">{entry.message}</p>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>

        <div className="space-y-6">
          <Card title="Commander">
            <p className="mb-3 text-sm text-slate-600">
              Current: <strong>{incident.commanderName ?? 'Unassigned'}</strong>
            </p>
            <Select value={commander} onChange={(event) => setCommander(event.target.value)}>
              <option value="">Unassigned</option>
              {members.map((member) => (
                <option key={member.id} value={member.id}>
                  {member.displayName} ({member.role})
                </option>
              ))}
            </Select>
            <Button
              className="mt-3"
              variant="secondary"
              disabled={busy}
              onClick={() =>
                void run(async () => {
                  await api(`/api/incidents/${id}/commander`, {
                    method: 'PATCH',
                    body: JSON.stringify({ userId: commander || null }),
                  })
                }, 'Commander saved.')
              }
            >
              Assign commander
            </Button>
          </Card>

          <Card title="Timeline" description="Append-only history of this incident.">
            <ol className="space-y-3">
              {timeline.map((entry) => (
                <li key={entry.id} className="border-l-2 border-slate-200 pl-3">
                  <p className="text-sm font-medium text-slate-800">{entry.description}</p>
                  <p className="text-xs text-slate-500">
                    {formatDateTime(entry.createdAt)} {entry.actorName ? `· ${entry.actorName}` : ''}
                  </p>
                </li>
              ))}
            </ol>
          </Card>
        </div>
      </div>
    </div>
  )
}
