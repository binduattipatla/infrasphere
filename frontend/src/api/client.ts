import { ApiError } from './errors'
import {
  accessTokenNeedsRefresh,
  clearTokens,
  getAccessToken,
  getRefreshToken,
  hasRefreshSession,
  setAccessToken,
  setRefreshToken,
} from './tokenStore'
import type { AuthResponse, ProblemDetails } from './types'

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '/api/v1').replace(/\/$/, '')

/** Endpoints that must never trigger a token refresh, because they are how you get one. */
const NO_REFRESH_PATHS = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/forgot-password', '/auth/reset-password']

/**
 * Called when the session cannot be recovered. The auth context registers a handler that
 * clears its state and routes to the sign-in page.
 */
type SessionEndedHandler = () => void
let onSessionEnded: SessionEndedHandler = () => {}

export function setSessionEndedHandler(handler: SessionEndedHandler): void {
  onSessionEnded = handler
}

/**
 * The single in-flight refresh.
 *
 * Without this, a page that fires five requests at once on load would send five refreshes
 * with the same token. The first rotates it; the other four then present an
 * already-rotated token, which the API correctly reads as theft and responds to by
 * revoking every session the user has. So concurrent callers wait on one promise.
 */
let refreshInFlight: Promise<string | null> | null = null

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  /** Send without an Authorization header and never attempt a refresh. */
  anonymous?: boolean
  signal?: AbortSignal
}

export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { method = 'GET', body, anonymous = false, signal } = options
  const canRefresh = !anonymous && !NO_REFRESH_PATHS.some((p) => path.startsWith(p))

  // Refresh proactively when the token is about to expire, so the common case is one
  // request rather than a 401 followed by a retry.
  if (canRefresh && hasRefreshSession() && accessTokenNeedsRefresh()) {
    await refreshAccessToken()
  }

  let response = await send(path, method, body, anonymous, signal)

  if (response.status === 401 && canRefresh && hasRefreshSession()) {
    const renewed = await refreshAccessToken()
    if (renewed) {
      response = await send(path, method, body, anonymous, signal)
    }
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  if (response.status === 204) {
    return undefined as T
  }

  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

async function send(
  path: string,
  method: string,
  body: unknown,
  anonymous: boolean,
  signal: AbortSignal | undefined,
): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' }

  if (body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }

  if (!anonymous) {
    const token = getAccessToken()
    if (token) {
      headers.Authorization = `Bearer ${token}`
    }
  }

  // The refresh token is an httpOnly cookie; include credentials so it reaches the auth
  // endpoints even when the API is on another origin. CORS on the API names the origins.
  const init: RequestInit = { method, headers, credentials: 'include' }
  if (body !== undefined) init.body = JSON.stringify(body)
  if (signal) init.signal = signal

  try {
    return await fetch(`${API_BASE}${path}`, init)
  } catch (cause) {
    // fetch rejects only for network-level failures — DNS, refused connection, CORS.
    // Everything else, including a 500, resolves with a response.
    if (cause instanceof DOMException && cause.name === 'AbortError') {
      throw cause
    }
    throw new ApiError(0, null, 'Could not reach the InfraSphere API. Check your connection and try again.')
  }
}

/**
 * Exchanges the stored refresh token for a new pair, collapsing concurrent callers onto
 * one request. Resolves to the new access token, or null when the session is over.
 */
export function refreshAccessToken(): Promise<string | null> {
  if (refreshInFlight) {
    return refreshInFlight
  }

  refreshInFlight = (async () => {
    if (!hasRefreshSession()) return null
    // Usually undefined: the token is in the httpOnly cookie the browser sends itself.
    const refreshToken = getRefreshToken() ?? undefined

    try {
      const response = await send('/auth/refresh', 'POST', { refreshToken }, true, undefined)

      if (!response.ok) {
        // A refused refresh is terminal: expired, revoked, or reuse was detected. There
        // is nothing to retry with.
        clearTokens()
        onSessionEnded()
        return null
      }

      const session = (await response.json()) as AuthResponse
      setAccessToken(session.accessToken, session.accessTokenExpiresAtUtc)
      setRefreshToken(session.refreshToken)
      return session.accessToken
    } catch {
      // A network failure is not proof the session is invalid, so the tokens are kept and
      // the next attempt can succeed.
      return null
    } finally {
      refreshInFlight = null
    }
  })()

  return refreshInFlight
}

async function toApiError(response: Response): Promise<ApiError> {
  let problem: Partial<ProblemDetails> | null = null

  try {
    const text = await response.text()
    if (text) problem = JSON.parse(text) as Partial<ProblemDetails>
  } catch {
    // A non-JSON error body (a proxy's HTML error page, say). Fall back to the status.
  }

  return new ApiError(response.status, problem, defaultMessageFor(response.status))
}

function defaultMessageFor(status: number): string {
  switch (status) {
    case 400:
      return 'The request could not be processed.'
    case 401:
      return 'Please sign in to continue.'
    case 403:
      return 'You do not have permission to do that.'
    case 404:
      return 'That was not found.'
    case 409:
      return 'That conflicts with existing data.'
    case 503:
      return 'InfraSphere is temporarily unavailable. Try again shortly.'
    default:
      return 'Something went wrong. Please try again.'
  }
}
