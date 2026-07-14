import { useContext } from 'react'
import { AuthContext } from './AuthContext'
import type { AuthState } from './AuthContext'

/**
 * Access to the current session.
 *
 * Throws rather than returning null when used outside the provider: that is a wiring
 * mistake, and failing at the point of use is far easier to diagnose than a component
 * that silently behaves as if nobody is signed in.
 */
export function useAuth(): AuthState {
  const context = useContext(AuthContext)

  if (context === null) {
    throw new Error('useAuth must be used inside an <AuthProvider>.')
  }

  return context
}
