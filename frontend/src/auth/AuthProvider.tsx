import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { toast } from 'sonner'
import { apiFetch, logoutSession, refreshSession, setAccessToken, setAuthFailureHandler } from '../lib/api'
import type { AuthResponse, AuthUser } from '../types/api'
import { AuthContext, type AuthContextValue, type AuthStatus } from './useAuth'

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<AuthStatus>('loading')
  const [user, setUser] = useState<AuthUser | null>(null)

  const applySession = useCallback((session: AuthResponse) => {
    setAccessToken(session.accessToken)
    setUser(session.user)
    setStatus('authenticated')
  }, [])

  // Cached pages must not stay visible to the next person using this browser.
  const endSession = useCallback(() => {
    setAccessToken(null)
    setUser(null)
    setStatus('anonymous')
    queryClient.clear()
  }, [queryClient])

  useEffect(() => {
    setAuthFailureHandler(endSession)

    let active = true
    refreshSession()
      .then((session) => {
        if (!active) return
        if (session) applySession(session)
        else endSession()
      })
      .catch(() => {
        if (active) endSession()
      })

    return () => {
      active = false
    }
  }, [applySession, endSession])

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      async login(username, password) {
        applySession(await apiFetch<AuthResponse>('/auth/login', { method: 'POST', json: { username, password } }))
      },
      async logout() {
        try {
          await logoutSession()
          endSession()
        } catch {
          // The refresh cookie still works, so showing "signed out" here would be false.
          toast.error('ออกจากระบบไม่สำเร็จ กรุณาลองอีกครั้ง')
        }
      },
      async changePassword(currentPassword, newPassword) {
        applySession(
          await apiFetch<AuthResponse>('/auth/change-password', {
            method: 'POST',
            json: { currentPassword, newPassword },
          }),
        )
      },
    }),
    [status, user, applySession, endSession],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
