import { useEffect, useState } from 'react'

type Health = {
  status: string
  service: string
  database: string
  timeUtc: string
}

type LoadState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; health: Health }

function StatusBadge({ label, tone }: { label: string; tone: 'ok' | 'warn' | 'bad' }) {
  const colors = {
    ok: 'bg-emerald-50 text-emerald-700 ring-emerald-600/20',
    warn: 'bg-amber-50 text-amber-800 ring-amber-600/20',
    bad: 'bg-red-50 text-red-700 ring-red-600/20',
  }
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-sm font-medium ring-1 ring-inset ${colors[tone]}`}>
      <span aria-hidden="true" className={`size-1.5 rounded-full ${tone === 'ok' ? 'bg-emerald-500' : tone === 'warn' ? 'bg-amber-500' : 'bg-red-500'}`} />
      {label}
    </span>
  )
}

function App() {
  const [state, setState] = useState<LoadState>({ kind: 'loading' })

  useEffect(() => {
    let cancelled = false

    async function load() {
      try {
        const response = await fetch('/api/health')
        if (!response.ok) {
          throw new Error(`The API answered with HTTP ${response.status}`)
        }
        const health = (await response.json()) as Health
        if (!cancelled) setState({ kind: 'ready', health })
      } catch (error) {
        if (!cancelled) {
          setState({ kind: 'error', message: error instanceof Error ? error.message : 'Unknown error' })
        }
      }
    }

    void load()
    return () => {
      cancelled = true
    }
  }, [])

  return (
    <main className="min-h-screen bg-slate-50 px-6 py-16 text-slate-900">
      <div className="mx-auto max-w-2xl">
        <p className="text-sm font-semibold tracking-wide text-slate-500 uppercase">IncidentHub</p>
        <h1 className="mt-2 text-3xl font-semibold tracking-tight">Endpoint monitoring and incident response</h1>
        <p className="mt-2 text-slate-600">
          Open-source, self-hostable status and incident platform. This is the project skeleton from Chunk 0.
        </p>

        <section className="mt-8 rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
          <h2 className="text-lg font-medium">System health</h2>

          {state.kind === 'loading' && (
            <p className="mt-3 text-slate-500">Checking the API and database…</p>
          )}

          {state.kind === 'error' && (
            <div className="mt-3 rounded-lg bg-red-50 p-4 text-red-800">
              <p className="font-medium">The API could not be reached.</p>
              <p className="mt-1 text-sm">{state.message}</p>
            </div>
          )}

          {state.kind === 'ready' && (
            <dl className="mt-4 grid gap-3 sm:grid-cols-2">
              <div className="rounded-lg bg-slate-50 p-4">
                <dt className="text-sm text-slate-500">API</dt>
                <dd className="mt-1">
                  <StatusBadge label={state.health.status === 'ok' ? 'Online' : state.health.status} tone={state.health.status === 'ok' ? 'ok' : 'bad'} />
                </dd>
              </div>
              <div className="rounded-lg bg-slate-50 p-4">
                <dt className="text-sm text-slate-500">Database</dt>
                <dd className="mt-1">
                  {state.health.database === 'ok' && <StatusBadge label="Connected" tone="ok" />}
                  {state.health.database === 'not configured' && <StatusBadge label="Not configured" tone="warn" />}
                  {state.health.database === 'unavailable' && <StatusBadge label="Unavailable" tone="bad" />}
                </dd>
              </div>
              <div className="rounded-lg bg-slate-50 p-4 sm:col-span-2">
                <dt className="text-sm text-slate-500">Reported at</dt>
                <dd className="mt-1 font-mono text-sm">{new Date(state.health.timeUtc).toLocaleString()}</dd>
              </div>
            </dl>
          )}
        </section>
      </div>
    </main>
  )
}

export default App
