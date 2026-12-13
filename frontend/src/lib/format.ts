export function formatDateTime(value: string | null | undefined): string {
  if (!value) return 'Never'
  return new Date(value).toLocaleString(undefined, {
    dateStyle: 'medium',
    timeStyle: 'short',
  })
}

export function formatRelative(value: string | null | undefined): string {
  if (!value) return 'Never checked'
  const diffSeconds = Math.round((Date.now() - new Date(value).getTime()) / 1000)
  if (diffSeconds < 60) return 'Just now'
  if (diffSeconds < 3600) return `${Math.floor(diffSeconds / 60)} min ago`
  if (diffSeconds < 86400) return `${Math.floor(diffSeconds / 3600)} h ago`
  return `${Math.floor(diffSeconds / 86400)} d ago`
}

export function formatPercent(value: number | null | undefined): string {
  return value == null ? 'No data' : `${value.toFixed(2)}%`
}

export function formatInterval(seconds: number): string {
  if (seconds % 3600 === 0) return `${seconds / 3600} h`
  if (seconds % 60 === 0) return `${seconds / 60} min`
  return `${seconds} s`
}
