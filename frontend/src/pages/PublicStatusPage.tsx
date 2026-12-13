import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from '../lib/api'
import { formatDateTime, formatPercent } from '../lib/format'
import { Badge, Button, ErrorBox, Spinner, UptimeBar } from '../components/ui'

type HistoryBucket = { startUtc: string; total: number; successful: number }

type PublicService = {
  id: string
  name: string
  status: string
  uptime: Record<string, number | null>
  history: HistoryBucket[]
}

type PublicIncident = {
  id: string
  title: string
  severity: string
  status: string
  startedAt: string
  updatedAt?: string
  resolvedAt?: string | null
  services: string[]
  updates: Array<{ message: string; createdAt: string }>
}

type PublicPage = {
  organizationName: string
  name: string
  slug: string
  overallStatus: string
  lastUpdatedAt: string
  groups: Array<{ name: string; services: PublicService[] }>
  activeIncidents: PublicIncident[]
}

type HistoryPage = { items: PublicIncident[]; page: number; pageSize: number; total: number }

const overallMap: Record<string, { label: string; className: string }> = {
  Operational: { label: 'All Systems Operational', className: 'bg-emerald-600' },
  PartialOutage: { label: 'Partial System Outage', className: 'bg-amber-500' },
  MajorOutage: { label: 'Major Service Outage', className: 'bg-red-600' },
  Maintenance: { label: 'Scheduled Maintenance', className: 'bg-blue-600' },
  Unknown: { label: 'Status Unknown', className: 'bg-slate-500' },
}

const serviceStatusMap: Record<string, { label: string; tone: 'ok' | 'warn' | 'bad' | 'neutral' | 'info' }> = {
  Operational: { label: 'Operational', tone: 'ok' },
  Degraded: { label: 'Degraded performance', tone: 'warn' },
  PartialOutage: { label: 'Partial outage', tone: 'warn' },
  MajorOutage: { label: 'Major outage', tone: 'bad' },
  Maintenance: { label: 'Maintenance', tone: 'info' },
  Unknown: { label: 'Unknown', tone: 'neutral' },
}

export function PublicStatusPage() {
  const { slug } = useParams()
  const [page, setPage] = useState<PublicPage | null>(null)
  const [history, setHistory] = useState<HistoryPage | null>(null)
  const [historyPage, setHistoryPage] = useState(1)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  useEffect(() => {
    let cancelled = false
    api<PublicPage>(`/api/public/status/${slug}`)
      .then((data) => {
        if (!cancelled) setPage(data)
      })
      .catch((err: unknown) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : 'Could not load the status page.')
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })
    return () => {
      cancelled = true
    }
  }, [slug])

  useEffect(() => {
    let cancelled = false
    api<HistoryPage>(`/api/public/status/${slug}/incidents?page=${historyPage}`)
      .then((data) => {
        if (!cancelled) setHistory(data)
      })
      .catch(() => {
        // History is optional; the main page still works.
      })
    return () => {
      cancelled = true
    }
  }, [slug, historyPage])

  if (loading) {
    return (
      <main className="flex min-h-screen items-center justify-center">
        <Spinner label="Loading status…" />
      </main>
    )
  }

  if (error || !page) {
    return (
      <main className="mx-auto max-w-lg px-6 py-24">
        <ErrorBox message={error || 'Status page not found.'} />
        <p className="mt-4 text-sm text-slate-500">
          This status page is not published or does not exist. <Link to="/" className="underline">Go to IncidentHub</Link>
        </p>
      </main>
    )
  }

  const overall = overallMap[page.overallStatus] ?? overallMap.Unknown

  return (
    <main className="min-h-screen bg-slate-50 pb-16">
      <header className={`${overall.className} px-6 py-10 text-white`}>
        <div className="mx-auto max-w-4xl">
          <p className="text-sm font-medium opacity-80">{page.organizationName}</p>
          <h1 className="mt-1 text-2xl font-semibold tracking-tight">{page.name}</h1>
          <p className="mt-4 text-xl font-semibold">{overall.label}</p>
          <p className="mt-1 text-sm opacity-80">Last updated {formatDateTime(page.lastUpdatedAt)}</p>
        </div>
      </header>

      <div className="mx-auto max-w-4xl space-y-6 px-6">
        {page.activeIncidents.length > 0 && (
          <section className="-mt-4 space-y-3">
            {page.activeIncidents.map((incident) => (
              <article key={incident.id} className="rounded-xl border border-slate-200 bg-white p-5 shadow-sm">
                <div className="flex flex-wrap items-center gap-2">
                  <h2 className="font-semibold text-slate-900">{incident.title}</h2>
                  <Badge label={incident.severity} tone={incident.severity === 'Critical' ? 'bad' : incident.severity === 'Major' ? 'warn' : 'neutral'} />
                  <Badge label={incident.status} tone={incident.status === 'Resolved' ? 'ok' : 'info'} />
                </div>
                <p className="mt-1 text-xs text-slate-500">
                  Started {formatDateTime(incident.startedAt)}
                  {incident.services.length > 0 ? ` · ${incident.services.join(', ')}` : ''}
                </p>
                {incident.updates.length > 0 && (
                  <ol className="mt-3 space-y-2 border-l-2 border-slate-200 pl-3">
                    {incident.updates.map((update, index) => (
                      <li key={index}>
                        <p className="text-sm text-slate-700">{update.message}</p>
                        <p className="text-xs text-slate-400">{formatDateTime(update.createdAt)}</p>
                      </li>
                    ))}
                  </ol>
                )}
              </article>
            ))}
          </section>
        )}

        <section className="space-y-6 pt-4">
          {page.groups.map((group) => (
            <div key={group.name} className="rounded-xl border border-slate-200 bg-white shadow-sm">
              <h2 className="border-b border-slate-100 px-5 py-3 text-sm font-semibold tracking-wide text-slate-600 uppercase">
                {group.name}
              </h2>
              <ul className="divide-y divide-slate-100">
                {group.services.map((service) => {
                  const status = serviceStatusMap[service.status] ?? serviceStatusMap.Unknown
                  return (
                    <li key={service.id} className="px-5 py-4">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="font-medium text-slate-900">{service.name}</p>
                        <Badge label={status.label} tone={status.tone} />
                      </div>
                      <div className="mt-3 grid gap-4 sm:grid-cols-2">
                        <div>
                          <div className="mb-1 flex gap-4 text-xs text-slate-500">
                            <span>24h: <strong className="text-slate-700">{formatPercent(service.uptime['24'])}</strong></span>
                            <span>7d: <strong className="text-slate-700">{formatPercent(service.uptime['168'])}</strong></span>
                            <span>90d: <strong className="text-slate-700">{formatPercent(service.uptime['2160'])}</strong></span>
                          </div>
                        </div>
                        <UptimeBar buckets={service.history} bucketHours={1} />
                      </div>
                    </li>
                  )
                })}
              </ul>
            </div>
          ))}
        </section>

        <section className="rounded-xl border border-slate-200 bg-white shadow-sm">
          <h2 className="border-b border-slate-100 px-5 py-3 text-sm font-semibold tracking-wide text-slate-600 uppercase">
            Past incidents
          </h2>
          {!history || history.items.length === 0 ? (
            <p className="px-5 py-6 text-sm text-slate-500">No resolved incidents.</p>
          ) : (
            <>
              <ul className="divide-y divide-slate-100">
                {history.items.map((incident) => (
                  <li key={incident.id} className="px-5 py-4">
                    <div className="flex flex-wrap items-center gap-2">
                      <p className="font-medium text-slate-900">{incident.title}</p>
                      <Badge label={incident.status} tone="ok" />
                    </div>
                    <p className="text-xs text-slate-500">
                      {formatDateTime(incident.startedAt)} → {formatDateTime(incident.resolvedAt ?? null)}
                      {incident.services.length > 0 ? ` · ${incident.services.join(', ')}` : ''}
                    </p>
                    {incident.updates.length > 0 && (
                      <p className="mt-1 text-sm text-slate-600">{incident.updates.at(-1)?.message}</p>
                    )}
                  </li>
                ))}
              </ul>
              <div className="flex items-center justify-between px-5 py-3 text-sm">
                <span className="text-slate-500">{history.total} resolved incidents</span>
                <div className="flex gap-2">
                  <Button variant="secondary" disabled={historyPage <= 1} onClick={() => setHistoryPage((value) => value - 1)}>
                    Previous
                  </Button>
                  <Button
                    variant="secondary"
                    disabled={historyPage * history.pageSize >= history.total}
                    onClick={() => setHistoryPage((value) => value + 1)}
                  >
                    Next
                  </Button>
                </div>
              </div>
            </>
          )}
        </section>

        <footer className="pt-4 text-center text-xs text-slate-400">
          Powered by IncidentHub · times are shown in your local timezone
        </footer>
      </div>
    </main>
  )
}
