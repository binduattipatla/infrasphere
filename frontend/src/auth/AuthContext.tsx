import { createContext, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { authApi } from '@/api/auth'
import { refreshAccessToken, setSessionEndedHandler } from '@/api/client'
import {
  clearTokens,
  getRefreshToken,
  hasRefreshSession,
  setAccessToken,
  setRefreshToken,
} from '@/api/tokenStore'
import type { AuthResponse, CurrentUser, LoginRequest, RegisterRequest, RegisterResponse } from '@/api/types'

export interface AuthState {
  /** The signed-in user, or null. */
  user: CurrentUser | null
  /**
   * True until the initial "do we have a session?" check finishes. Routes must wait for
   * this, or a signed-in user hitting refresh is bounced to the sign-in page for a frame.
   */
  isRestoring: boolean
  isAuthenticated: boolean
  login: (credentials: LoginRequest) => Promise<CurrentUser>
  register: (details: RegisterRequest) => Promise<RegisterResponse>
  logout: () => Promise<void>
  /** Re-reads the current user, e.g. after an administrator changes their roles. */
  refreshUser: () => Promise<void>
  hasPermission: (permission: string) => boolean
  hasAnyPermission: (...permissions: string[]) => boolean
  hasRole: (role: string) => boolean
}

export const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<CurrentUser | null>(null)
  const [isRestoring, setIsRestoring] = useState(true)

  // Held in a ref so the effect below can read the latest value without re-subscribing.
  const permissionSet = useRef<Set<string>>(new Set())
  permissionSet.current = useMemo(() => new Set(user?.permissions ?? []), [user])

  const applySession = useCallback((session: AuthResponse) => {
    setAccessToken(session.accessToken, session.accessTokenExpiresAtUtc)
    setRefreshToken(session.refreshToken)
    setUser(session.user)
  }, [])

  const endSession = useCallback(() => {
    clearTokens()
    setUser(null)
  }, [])

  // The client calls this when a refresh is refused, which is the one place a session can
  // end without the user asking.
  useEffect(() => {
    setSessionEndedHandler(endSession)
    return () => setSessionEndedHandler(() => {})
  }, [endSession])

  // On first load, try to turn the refresh cookie back into a session.
  useEffect(() => {
    let cancelled = false

    async function restore() {
      if (!hasRefreshSession()) {
        if (!cancelled) setIsRestoring(false)
        return
      }

      try {
        const token = await refreshAccessToken()
        if (cancelled) return

        if (!token) {
          endSession()
          return
        }

        // The refresh response carries a user, but /auth/me is the authoritative view:
        // roles may have changed since the token was minted.
        const current = await authApi.me()
        if (!cancelled) setUser(current)
      } catch {
        if (!cancelled) endSession()
      } finally {
        if (!cancelled) setIsRestoring(false)
      }
    }

    void restore()
    return () => {
      cancelled = true
    }
  }, [endSession])

  const login = useCallback(
    async (credentials: LoginRequest) => {
      const session = await authApi.login(credentials)
      applySession(session)
      return session.user
    },
    [applySession],
  )

  const register = useCallback(
    async (details: RegisterRequest) => {
      const result = await authApi.register(details)
      if (result.session) {
        applySession(result.session)
      }
      return result
    },
    [applySession],
  )

  const logout = useCallback(async () => {
    const hadSession = hasRefreshSession()
    const refreshToken = getRefreshToken() ?? undefined

    // Clear locally first. If the network call fails the user is still signed out here,
    // and the token expires on its own server-side.
    endSession()

    if (hadSession) {
      try {
        // The API revokes the session and clears the cookie.
        await authApi.logout(refreshToken)
      } catch {
        // Nothing useful to tell the user: they are signed out either way.
      }
    }
  }, [endSession])

  const refreshUser = useCallback(async () => {
    const current = await authApi.me()
    setUser(current)
  }, [])

  const value = useMemo<AuthState>(
    () => ({
      user,
      isRestoring,
      isAuthenticated: user !== null,
      login,
      register,
      logout,
      refreshUser,
      hasPermission: (permission: string) => permissionSet.current.has(permission),
      hasAnyPermission: (...permissions: string[]) => permissions.some((p) => permissionSet.current.has(p)),
      hasRole: (role: string) => user?.roles.includes(role) ?? false,
    }),
    [user, isRestoring, login, register, logout, refreshUser],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
