import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api } from './api'

export type Membership = {
  organizationId: string
  organizationName: string
  slug: string
  role: 'Owner' | 'Member'
}

export type Me = {
  id: string
  email: string
  displayName: string
  isPlatformManager: boolean
  organizations: Membership[]
}

type AuthValue = {
  me: Me | null
  loading: boolean
  refresh: () => Promise<void>
  login: (email: string, password: string) => Promise<Me>
  register: (email: string, password: string, displayName: string) => Promise<Me>
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [me, setMe] = useState<Me | null>(null)
  const [loading, setLoading] = useState(true)

  const refresh = useCallback(async () => {
    try {
      setMe(await api<Me>('/api/auth/me'))
    } catch {
      setMe(null)
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void refresh()
  }, [refresh])

  const login = useCallback(async (email: string, password: string) => {
    const result = await api<Me>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password }),
    })
    setMe(result)
    return result
  }, [])

  const register = useCallback(async (email: string, password: string, displayName: string) => {
    const result = await api<Me>('/api/auth/register', {
      method: 'POST',
      body: JSON.stringify({ email, password, displayName }),
    })
    setMe(result)
    return result
  }, [])

  const logout = useCallback(async () => {
    try {
      await api('/api/auth/logout', { method: 'POST' })
    } finally {
      setMe(null)
    }
  }, [])

  const value = useMemo(
    () => ({ me, loading, refresh, login, register, logout }),
    [me, loading, refresh, login, register, logout],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const value = useContext(AuthContext)
  if (!value) {
    throw new Error('useAuth must be used inside AuthProvider')
  }
  return value
}
