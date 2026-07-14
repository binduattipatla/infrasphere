/**
 * Where the two tokens live in the browser.
 *
 * The access token is held in a module variable and never written to storage: it is the
 * credential that actually opens doors, and anything in `localStorage` is readable by any
 * script that ends up on the page. Keeping it in memory means a page reload loses it,
 * which is fine — the refresh token buys a new one.
 *
 * The refresh token does have to survive a reload, so it goes in `localStorage`. That is
 * the weaker half of this design and it is a deliberate, temporary trade-off: the API
 * currently returns the refresh token in the response body, so the browser has to put it
 * somewhere. The intended end state is for the API to set it as an httpOnly, Secure,
 * SameSite=Strict cookie scoped to the refresh endpoint, at which point this module keeps
 * only the access token and the storage below goes away. Rotation and reuse detection on
 * the server are what limit the damage until then: a stolen refresh token works once, and
 * using it ends every session for that user.
 */

const REFRESH_TOKEN_KEY = 'infrasphere.refreshToken'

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

export function getRefreshToken(): string | null {
  try {
    return localStorage.getItem(REFRESH_TOKEN_KEY)
  } catch {
    // Private browsing, or storage disabled. The session simply will not survive a
    // reload; everything else still works.
    return null
  }
}

export function setRefreshToken(token: string | null): void {
  try {
    if (token === null) {
      localStorage.removeItem(REFRESH_TOKEN_KEY)
    } else {
      localStorage.setItem(REFRESH_TOKEN_KEY, token)
    }
  } catch {
    // Ignore: an unstorable refresh token is a degraded session, not a broken one.
  }
}

export function clearTokens(): void {
  setAccessToken(null)
  setRefreshToken(null)
}
