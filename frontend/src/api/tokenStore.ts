/**
 * Where the tokens live in the browser.
 *
 * The access token is held in a module variable and never written to storage: it is the
 * credential that actually opens doors, and anything in `localStorage` is readable by any
 * script that ends up on the page. A page reload loses it, which is fine — the refresh
 * token buys a new one.
 *
 * The refresh token is an httpOnly, SameSite=Strict cookie that the API sets and only the
 * API can read; no script here ever sees it. What this module keeps is a flag saying a
 * session exists, so a reload knows to try a refresh. If an API is configured to return
 * the token in the body as well (`Auth:ReturnRefreshTokenInBody`, for cookie-less
 * clients), it is kept and sent as before — but a browser deployment should leave that off.
 */

const REFRESH_TOKEN_KEY = 'infrasphere.refreshToken'
const SESSION_KEY = 'infrasphere.session'

let accessToken: string | null = null
let accessTokenExpiresAt: number | null = null

export function getAccessToken(): string | null {
  return accessToken
}

export function setAccessToken(token: string | null, expiresAtUtc?: string): void {
  accessToken = token
  accessTokenExpiresAt = token && expiresAtUtc ? Date.parse(expiresAtUtc) : null
}

/**
 * True when the access token is missing, or close enough to expiry that a request made
 * now would probably arrive after it dies. Refreshing early avoids a guaranteed 401.
 */
export function accessTokenNeedsRefresh(skewMs = 30_000): boolean {
  if (!accessToken) return true
  if (accessTokenExpiresAt === null) return false
  return Date.now() >= accessTokenExpiresAt - skewMs
}

/** The refresh token, only when the API returned it in the body. Usually null: it is in a cookie. */
export function getRefreshToken(): string | null {
  try {
    return localStorage.getItem(REFRESH_TOKEN_KEY)
  } catch {
    return null
  }
}

/** Whether there is a session a refresh could restore — by cookie or by stored token. */
export function hasRefreshSession(): boolean {
  try {
    return localStorage.getItem(SESSION_KEY) !== null || localStorage.getItem(REFRESH_TOKEN_KEY) !== null
  } catch {
    // Storage disabled: try anyway; the cookie may still be there.
    return true
  }
}

/**
 * Records a new session. An empty token means the API kept it in the cookie, which is the
 * normal case; `null` means the session is over.
 */
export function setRefreshToken(token: string | null): void {
  try {
    if (token === null) {
      localStorage.removeItem(REFRESH_TOKEN_KEY)
      localStorage.removeItem(SESSION_KEY)
      return
    }

    localStorage.setItem(SESSION_KEY, '1')
    if (token) localStorage.setItem(REFRESH_TOKEN_KEY, token)
    else localStorage.removeItem(REFRESH_TOKEN_KEY)
  } catch {
    // Ignore: an unstorable flag is a degraded session, not a broken one.
  }
}

export function clearTokens(): void {
  setAccessToken(null)
  setRefreshToken(null)
}
