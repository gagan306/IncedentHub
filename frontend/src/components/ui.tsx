import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, SelectHTMLAttributes } from 'react'
import { formatPercent } from '../lib/format'

export function cx(...classes: Array<string | false | null | undefined>): string {
  return classes.filter(Boolean).join(' ')
}

const buttonStyles = {
  primary: 'bg-slate-900 text-white hover:bg-slate-700',
  secondary: 'bg-white text-slate-700 ring-1 ring-inset ring-slate-300 hover:bg-slate-50',
  danger: 'bg-red-600 text-white hover:bg-red-500',
  ghost: 'text-slate-600 hover:bg-slate-100',
}

export function Button({
  variant = 'primary',
  className,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: keyof typeof buttonStyles }) {
  return (
    <button
      {...props}
      className={cx(
        'inline-flex items-center justify-center gap-2 rounded-lg px-3.5 py-2 text-sm font-medium transition disabled:cursor-not-allowed disabled:opacity-50',
        buttonStyles[variant],
        className,
      )}
    />
  )
}

export const inputClass =
  'block w-full rounded-lg border-0 bg-white px-3 py-2 text-sm text-slate-900 ring-1 ring-inset ring-slate-300 placeholder:text-slate-400 focus:ring-2 focus:ring-inset focus:ring-slate-900'

export function Input(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={cx(inputClass, props.className)} />
}

export function Select(props: SelectHTMLAttributes<HTMLSelectElement>) {
  return <select {...props} className={cx(inputClass, 'pr-8', props.className)} />
}

export function Field({
  label,
  error,
  hint,
  children,
}: {
  label: string
  error?: string
  hint?: string
  children: ReactNode
}) {
  return (
    <label className="block">
      <span className="mb-1.5 block text-sm font-medium text-slate-700">{label}</span>
      {children}
      {hint && <span className="mt-1 block text-xs text-slate-500">{hint}</span>}
      {error && <span className="mt-1 block text-xs text-red-600">{error}</span>}
    </label>
  )
}

export function Card({
  title,
  description,
  actions,
  children,
  className,
}: {
  title?: string
  description?: string
  actions?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <section className={cx('rounded-xl border border-slate-200 bg-white shadow-sm', className)}>
      {(title || actions) && (
        <header className="flex flex-wrap items-start justify-between gap-3 border-b border-slate-100 px-5 py-4">
          <div>
            {title && <h2 className="text-base font-semibold text-slate-900">{title}</h2>}
            {description && <p className="mt-0.5 text-sm text-slate-500">{description}</p>}
          </div>
          {actions}
        </header>
      )}
      <div className="px-5 py-4">{children}</div>
    </section>
  )
}

export function PageHeader({
  title,
  description,
  actions,
}: {
  title: string
  description?: string
  actions?: ReactNode
}) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-slate-900">{title}</h1>
        {description && <p className="mt-1 text-sm text-slate-500">{description}</p>}
      </div>
      {actions}
    </div>
  )
}

export function Spinner({ label = 'Loading…' }: { label?: string }) {
  return (
    <div className="flex items-center gap-3 py-6 text-sm text-slate-500" role="status">
      <span className="size-4 animate-spin rounded-full border-2 border-slate-300 border-t-slate-800" aria-hidden="true" />
      {label}
    </div>
  )
}

export function EmptyState({
  title,
  description,
  action,
}: {
  title: string
  description?: string
  action?: ReactNode
}) {
  return (
    <div className="rounded-lg border border-dashed border-slate-300 bg-slate-50 px-6 py-10 text-center">
      <p className="font-medium text-slate-800">{title}</p>
      {description && <p className="mx-auto mt-1 max-w-md text-sm text-slate-500">{description}</p>}
      {action && <div className="mt-4">{action}</div>}
    </div>
  )
}

export function ErrorBox({ message }: { message: string }) {
  return (
    <div className="rounded-lg bg-red-50 px-4 py-3 text-sm text-red-800 ring-1 ring-inset ring-red-200" role="alert">
      {message}
    </div>
  )
}

export function SuccessBox({ message }: { message: string }) {
  return (
    <div className="rounded-lg bg-emerald-50 px-4 py-3 text-sm text-emerald-800 ring-1 ring-inset ring-emerald-200" role="status">
      {message}
    </div>
  )
}

type Tone = 'ok' | 'warn' | 'bad' | 'neutral' | 'info'

const toneStyles: Record<Tone, { badge: string; dot: string }> = {
  ok: { badge: 'bg-emerald-50 text-emerald-700 ring-emerald-600/20', dot: 'bg-emerald-500' },
  warn: { badge: 'bg-amber-50 text-amber-800 ring-amber-600/20', dot: 'bg-amber-500' },
  bad: { badge: 'bg-red-50 text-red-700 ring-red-600/20', dot: 'bg-red-500' },
  neutral: { badge: 'bg-slate-100 text-slate-600 ring-slate-500/20', dot: 'bg-slate-400' },
  info: { badge: 'bg-blue-50 text-blue-700 ring-blue-600/20', dot: 'bg-blue-500' },
}

export function Badge({ label, tone = 'neutral' }: { label: string; tone?: Tone }) {
  const styles = toneStyles[tone]
  return (
    <span className={cx('inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-medium ring-1 ring-inset', styles.badge)}>
      <span aria-hidden="true" className={cx('size-1.5 rounded-full', styles.dot)} />
      {label}
    </span>
  )
}

export function MonitorStatusBadge({ status }: { status: string }) {
  if (status === 'Up') return <Badge label="Up" tone="ok" />
  if (status === 'Down') return <Badge label="Down" tone="bad" />
  return <Badge label="Not yet checked" tone="neutral" />
}

export function ServiceStatusBadge({ status }: { status: string }) {
  const map: Record<string, { label: string; tone: Tone }> = {
    Operational: { label: 'Operational', tone: 'ok' },
    Degraded: { label: 'Degraded performance', tone: 'warn' },
    PartialOutage: { label: 'Partial outage', tone: 'warn' },
    MajorOutage: { label: 'Major outage', tone: 'bad' },
    Maintenance: { label: 'Maintenance', tone: 'info' },
    Unknown: { label: 'Unknown', tone: 'neutral' },
  }
  const entry = map[status] ?? { label: status, tone: 'neutral' as Tone }
  return <Badge label={entry.label} tone={entry.tone} />
}

export function UptimeBar({
  buckets,
  bucketHours,
}: {
  buckets: Array<{ startUtc: string; total: number; successful: number }>
  bucketHours: number
}) {
  if (buckets.length === 0) {
    return <p className="text-sm text-slate-500">No checks in this period yet.</p>
  }

  return (
    <div>
      <div className="flex h-10 items-end gap-0.5" role="img" aria-label="Uptime history">
        {buckets.map((bucket) => {
          const percent = bucket.total === 0 ? 0 : (bucket.successful / bucket.total) * 100
          const color =
            bucket.total === 0
              ? 'bg-slate-200'
              : percent === 100
                ? 'bg-emerald-500'
                : percent >= 90
                  ? 'bg-amber-500'
                  : 'bg-red-500'
          return (
            <div
              key={bucket.startUtc}
              className={cx('flex-1 rounded-sm', color)}
              style={{ height: `${Math.max(percent, 8)}%` }}
              title={`${new Date(bucket.startUtc).toLocaleString()} · ${formatPercent(percent)} (${bucket.successful}/${bucket.total})`}
            />
          )
        })}
      </div>
      <div className="mt-1 flex justify-between text-xs text-slate-400">
        <span>{bucketHours === 1 ? 'Hourly' : 'Daily'} history</span>
        <span>{buckets.length} buckets</span>
      </div>
    </div>
  )
}
