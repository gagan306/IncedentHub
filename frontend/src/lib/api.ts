export class ApiError extends Error {
  status: number
  fieldErrors: Record<string, string[]>

  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

type ValidationProblem = {
  title?: string
  detail?: string
  message?: string
  errors?: Record<string, string[]>
}

function parseJson(text: string): unknown {
  try {
    return JSON.parse(text)
  } catch {
    return null
  }
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const response = await fetch(path, {
    credentials: 'include',
    ...options,
    headers: {
      ...(options.body ? { 'Content-Type': 'application/json' } : {}),
      ...options.headers,
    },
  })

  if (response.status === 204) {
    return undefined as T
  }

  const text = await response.text()
  const data = text ? (parseJson(text) as ValidationProblem | null) : null

  if (!response.ok) {
    const fieldErrors = data?.errors ?? {}
    let message =
      data?.message ??
      data?.detail ??
      (Object.values(fieldErrors)[0]?.[0]) ??
      `Request failed with HTTP ${response.status}.`

    if (response.status === 401) {
      message = 'Your session expired. Please sign in again.'
    } else if (response.status === 403) {
      message = 'You do not have permission to do that.'
    } else if (response.status === 404) {
      message = 'The requested item was not found.'
    }

    throw new ApiError(response.status, message, fieldErrors)
  }

  return data as T
}

export function jsonBody(value: unknown): RequestInit {
  return { method: 'POST', body: JSON.stringify(value) }
}
