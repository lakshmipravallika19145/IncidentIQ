import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { api, setUnauthorizedHandler, tokenStore } from './api'
import type { AuthResponse, User } from './types'

interface AuthState {
  user: User | null
  loading: boolean
  isAdmin: boolean
  canWrite: boolean
  login: (email: string, password: string) => Promise<void>
  register: (email: string, password: string, displayName: string, role: 'Developer' | 'Viewer') => Promise<void>
  logout: () => void
}

const Ctx = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [loading, setLoading] = useState(!!tokenStore.get())
  const qc = useQueryClient()

  const logout = useCallback(() => {
    tokenStore.clear()
    setUser(null)
    qc.clear()
  }, [qc])

  useEffect(() => {
    setUnauthorizedHandler(logout)
    return () => setUnauthorizedHandler(null)
  }, [logout])

  useEffect(() => {
    if (!tokenStore.get()) return
    api<User>('/auth/me').then(setUser).catch(() => tokenStore.clear()).finally(() => setLoading(false))
  }, [])

  const accept = (r: AuthResponse) => { tokenStore.set(r.token); setUser(r.user) }

  const value = useMemo<AuthState>(() => ({
    user,
    loading,
    isAdmin: !!user?.roles.includes('Admin'),
    canWrite: !!user?.roles.some(r => r === 'Admin' || r === 'Developer'),
    login: async (email, password) => accept(await api<AuthResponse>('/auth/login', { method: 'POST', body: { email, password } })),
    register: async (email, password, displayName, role) =>
      accept(await api<AuthResponse>('/auth/register', { method: 'POST', body: { email, password, displayName, role } })),
    logout,
  }), [user, loading, logout])

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

export function useAuth() {
  const v = useContext(Ctx)
  if (!v) throw new Error('useAuth must be used inside AuthProvider')
  return v
}
