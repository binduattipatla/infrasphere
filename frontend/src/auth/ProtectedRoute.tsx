import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { useAuth } from './useAuth'

interface ProtectedRouteProps {
  /** When given, the user must hold at least one of these permissions. */
  anyOf?: string[]
}

/**
 * Gates a branch of the route tree behind a session, and optionally a permission.
 *
 * Three states, and getting them confused is the classic bug here: still restoring (wait),
 * not signed in (redirect to sign-in, remembering where they were headed), signed in but
 * not permitted (show a refusal — redirecting to sign-in would suggest the wrong fix).
 */
export function ProtectedRoute({ anyOf }: ProtectedRouteProps) {
  const { isAuthenticated, isRestoring, hasAnyPermission } = useAuth()
  const location = useLocation()

  if (isRestoring) {
    return (
      <div className="page-centre" role="status" aria-live="polite">
        <span className="spinner" aria-hidden="true" />
        <p className="muted">Restoring your session…</p>
      </div>
    )
  }

  if (!isAuthenticated) {
    // `state.from` lets the sign-in page send them back where they were going.
    return <Navigate to="/login" state={{ from: location }} replace />
  }

  if (anyOf && anyOf.length > 0 && !hasAnyPermission(...anyOf)) {
    return (
      <div className="page-centre">
        <div className="card card--narrow">
          <h1 className="card__title">Not available to you</h1>
          <p className="muted">
            Your account does not have permission to view this page. If you think it should,
            ask an administrator to review your roles.
          </p>
        </div>
      </div>
    )
  }

  return <Outlet />
}

/**
 * The mirror image: keeps a signed-in user out of the sign-in and registration pages.
 */
export function AnonymousOnlyRoute() {
  const { isAuthenticated, isRestoring } = useAuth()

  if (isRestoring) {
    return (
      <div className="page-centre" role="status" aria-live="polite">
        <span className="spinner" aria-hidden="true" />
      </div>
    )
  }

  return isAuthenticated ? <Navigate to="/" replace /> : <Outlet />
}
