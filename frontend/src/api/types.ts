/**
 * Mirrors the DTOs in `InfraSphere.Application/DTOs`. Keep the two in step: these types
 * are the contract, and TypeScript will not notice if the C# side changes underneath them.
 */

export type UserStatus = 'PendingActivation' | 'Active' | 'Suspended' | 'Deactivated'

export interface CurrentUser {
  id: string
  email: string
  firstName: string
  lastName: string
  fullName: string
  jobTitle: string | null
  phoneNumber: string | null
  primarySiteId: string | null
  primarySiteName: string | null
  status: UserStatus
  emailConfirmed: boolean
  lastLoginAtUtc: string | null
  roles: string[]
  /**
   * The flattened union of permissions across the user's roles. Used to decide what to
   * render — never to decide what is allowed. The API re-checks every one of these
   * server-side, so editing this array in the browser buys nothing.
   */
  permissions: string[]
}

export interface AuthResponse {
  tokenType: string
  accessToken: string
  accessTokenExpiresAtUtc: string
  refreshToken: string
  refreshTokenExpiresAtUtc: string
  user: CurrentUser
}

export interface RegisterResponse {
  userId: string
  email: string
  requiresEmailConfirmation: boolean
  /** Present only when the account is immediately usable. */
  session: AuthResponse | null
  message: string
}

export interface MessageResponse {
  message: string
}

export interface LoginRequest {
  email: string
  password: string
}

export interface RegisterRequest {
  email: string
  password: string
  confirmPassword: string
  firstName: string
  lastName: string
  phoneNumber?: string
  jobTitle?: string
}

export interface ForgotPasswordRequest {
  email: string
}

export interface ResetPasswordRequest {
  token: string
  newPassword: string
  confirmPassword: string
}

export interface ChangePasswordRequest {
  currentPassword: string
  newPassword: string
  confirmPassword: string
}

/**
 * The RFC 7807 problem document the API returns for every failure, plus the two
 * extensions InfraSphere adds.
 */
export interface ProblemDetails {
  status: number
  title: string
  detail?: string
  instance?: string
  /** Stable machine-readable code — branch on this, never on `detail`. */
  code?: string
  /** Identifies the request in the API's logs. Also the X-Correlation-ID response header. */
  traceId?: string
  /** Per-field validation messages, keyed by the camelCase field name that was sent. */
  errors?: Record<string, string[]>
}
