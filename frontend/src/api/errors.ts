import type { ProblemDetails } from './types'

/**
 * A failure the API reported, carrying the problem document so callers can branch on
 * `code` and surface per-field messages.
 */
export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly fieldErrors: Record<string, string[]>
  readonly traceId: string | undefined

  constructor(status: number, problem: Partial<ProblemDetails> | null, fallbackMessage: string) {
    super(problem?.detail || problem?.title || fallbackMessage)
    this.name = 'ApiError'
    this.status = status
    this.code = problem?.code
    this.fieldErrors = problem?.errors ?? {}
    this.traceId = problem?.traceId
  }

  /** True when the request never reached the API, or the API could not be understood. */
  get isNetworkError(): boolean {
    return this.status === 0
  }

  /** The first message for a field, if the API reported one. */
  fieldError(field: string): string | undefined {
    // The API keys field errors by the camelCase name the client sent (see
    // docs/api-standards.md). The capitalised lookup below is kept so the client also
    // works against an older API build that keyed them by C# property name.
    const exact = this.fieldErrors[field]
    if (exact?.length) return exact[0]

    const capitalised = field.charAt(0).toUpperCase() + field.slice(1)
    const alternative = this.fieldErrors[capitalised]
    return alternative?.length ? alternative[0] : undefined
  }

  /** Every field message flattened, for showing a summary above a form. */
  allFieldErrors(): string[] {
    return Object.values(this.fieldErrors).flat()
  }
}

/** Error codes the API returns. Mirrors `Application/Common/ErrorCodes.cs`. */
export const ErrorCodes = {
  invalidCredentials: 'auth.invalid_credentials',
  unauthenticated: 'auth.unauthenticated',
  forbidden: 'auth.forbidden',
  invalidRequest: 'validation.invalid_request',
  accountNotActive: 'auth.account_not_active',
  emailNotConfirmed: 'auth.email_not_confirmed',
  invalidRefreshToken: 'auth.invalid_refresh_token',
  refreshTokenExpired: 'auth.refresh_token_expired',
  refreshTokenRevoked: 'auth.refresh_token_revoked',
  invalidResetToken: 'auth.invalid_reset_token',
  selfRegistrationDisabled: 'auth.self_registration_disabled',
  emailAlreadyInUse: 'validation.email_already_in_use',
  passwordPolicy: 'validation.password_policy',
  passwordReused: 'validation.password_reused',
  cannotModifySelf: 'user.cannot_modify_self',
  lastAdministrator: 'user.last_administrator',
  systemRoleImmutable: 'role.system_role_immutable',
  roleInUse: 'role.in_use',
  concurrentUpdate: 'conflict.concurrent_update',
  siteOutOfScope: 'site.out_of_scope',
  siteCodeAlreadyInUse: 'validation.site_code_already_in_use',
  invalidTimezone: 'validation.invalid_timezone',
  assetNotFound: 'asset.not_found',
  assetTagAlreadyInUse: 'validation.asset_tag_already_in_use',
  barcodeAlreadyInUse: 'validation.barcode_already_in_use',
  categoryCodeAlreadyInUse: 'validation.category_code_already_in_use',
  locationCodeAlreadyInUse: 'validation.location_code_already_in_use',
  currencyRequired: 'validation.currency_required',
  assetIsRetired: 'asset.retired',
  hasActiveComponents: 'asset.has_active_components',
  invalidParentAsset: 'asset.invalid_parent',
  invalidStatusTransition: 'asset.invalid_status_transition',
  noChange: 'asset.no_change',
} as const
