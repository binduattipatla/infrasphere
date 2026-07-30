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

// ---------------------------------------------------------------------------
// Shared
// ---------------------------------------------------------------------------

/** The paged list shape every growable collection comes back in. See docs/api-standards.md §2. */
export interface PagedResult<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
  totalPages: number
  hasPrevious: boolean
  hasNext: boolean
}

// ---------------------------------------------------------------------------
// Sites and locations
// ---------------------------------------------------------------------------

export interface Site {
  id: string
  code: string
  name: string
  addressLine1?: string
  addressLine2?: string
  city?: string
  state?: string
  postalCode?: string
  country?: string
  timezoneId: string
  grossAreaSqFt?: number
  isActive: boolean
  createdAtUtc: string
  updatedAtUtc?: string
}

export interface SiteFields {
  name: string
  addressLine1?: string | null
  addressLine2?: string | null
  city?: string | null
  state?: string | null
  postalCode?: string | null
  country?: string | null
  timezoneId: string
  grossAreaSqFt?: number | null
}

export interface CreateSiteRequest extends SiteFields {
  code: string
}

export interface UpdateSiteRequest extends SiteFields {
  isActive: boolean
}

export const LOCATION_TYPES = ['Building', 'Floor', 'Zone', 'Room', 'External'] as const
export type LocationType = (typeof LOCATION_TYPES)[number]

export interface Location {
  id: string
  siteId: string
  parentLocationId?: string
  type: LocationType
  code: string
  name: string
  path: string
  depth: number
  grossAreaSqFt?: number
  isActive: boolean
}

export interface CreateLocationRequest {
  parentLocationId?: string | null
  type: LocationType
  code: string
  name: string
  grossAreaSqFt?: number | null
}

export interface UpdateLocationRequest {
  type: LocationType
  name: string
  grossAreaSqFt?: number | null
  isActive: boolean
}

// ---------------------------------------------------------------------------
// Assets
// ---------------------------------------------------------------------------

export const ASSET_STATUSES = ['Planned', 'InService', 'UnderMaintenance', 'OutOfService', 'Retired', 'Disposed'] as const
export type AssetStatus = (typeof ASSET_STATUSES)[number]

/** The statuses the status endpoint accepts. Retirement and disposal have their own. */
export const OPERATIONAL_STATUSES: AssetStatus[] = ['InService', 'UnderMaintenance', 'OutOfService']

export const CRITICALITIES = ['Low', 'Medium', 'High', 'Critical'] as const
export type AssetCriticality = (typeof CRITICALITIES)[number]

export type AssetLifecycleEventType =
  | 'Registered'
  | 'Commissioned'
  | 'Relocated'
  | 'Transferred'
  | 'StatusChanged'
  | 'Serviced'
  | 'Retired'
  | 'Disposed'
  | 'Updated'

export interface AssetCategory {
  id: string
  parentCategoryId?: string
  code: string
  name: string
  description?: string
  path: string
  depth: number
  defaultCriticality?: AssetCriticality
  expectedLifeMonths?: number
  isActive: boolean
}

export interface CreateAssetCategoryRequest {
  parentCategoryId?: string | null
  code: string
  name: string
  description?: string | null
  defaultCriticality?: AssetCriticality | null
  expectedLifeMonths?: number | null
}

export interface UpdateAssetCategoryRequest {
  name: string
  description?: string | null
  defaultCriticality?: AssetCriticality | null
  expectedLifeMonths?: number | null
  isActive: boolean
}

export interface AssetSummary {
  id: string
  assetTag: string
  name: string
  status: AssetStatus
  criticality: AssetCriticality
  categoryId: string
  categoryName: string
  siteId: string
  siteCode: string
  siteName: string
  locationId?: string
  locationName?: string
  locationPath?: string
  manufacturer?: string
  model?: string
  serialNumber?: string
  createdAtUtc: string
  updatedAtUtc?: string
}

export interface AssetReference {
  id: string
  assetTag: string
  name: string
  status: AssetStatus
}

export interface AssetDetail {
  id: string
  assetTag: string
  name: string
  description?: string
  status: AssetStatus
  criticality: AssetCriticality
  categoryId: string
  categoryName: string
  categoryPath: string
  siteId: string
  siteCode: string
  siteName: string
  locationId?: string
  locationName?: string
  locationPath?: string
  parentAsset?: AssetReference
  components: AssetReference[]
  manufacturer?: string
  model?: string
  serialNumber?: string
  barcode?: string
  purchaseDate?: string
  purchaseCost?: number
  currencyCode?: string
  commissionedOn?: string
  warrantyExpiresOn?: string
  expectedLifeMonths?: number
  retiredAtUtc?: string
  retirementReason?: string
  disposedAtUtc?: string
  notes?: string
  createdAtUtc: string
  updatedAtUtc?: string
  /** Send back on update; a stale value is refused with conflict.concurrent_update. */
  version: number
}

export interface AssetFields {
  assetTag: string
  name: string
  description?: string | null
  categoryId: string
  parentAssetId?: string | null
  criticality?: AssetCriticality | null
  manufacturer?: string | null
  model?: string | null
  serialNumber?: string | null
  barcode?: string | null
  purchaseDate?: string | null
  purchaseCost?: number | null
  currencyCode?: string | null
  warrantyExpiresOn?: string | null
  expectedLifeMonths?: number | null
  notes?: string | null
  commissionedOn?: string | null
}

export interface CreateAssetRequest extends AssetFields {
  siteId: string
  locationId?: string | null
  initialStatus?: 'Planned' | 'InService'
}

export interface UpdateAssetRequest extends AssetFields {
  version: number
}

export interface AssetLifecycleEvent {
  id: number
  eventType: AssetLifecycleEventType
  occurredAtUtc: string
  actorEmail?: string
  fromSiteName?: string
  toSiteName?: string
  fromLocationPath?: string
  toLocationPath?: string
  fromStatus?: AssetStatus
  toStatus?: AssetStatus
  notes?: string
  /** JSON as stored. For an update, `{ "changed": ["name", …] }`. */
  details?: string
}

export interface AssetSearchQuery {
  search?: string
  siteId?: string
  categoryId?: string
  locationId?: string
  status?: AssetStatus
  criticality?: AssetCriticality
  includeRetired?: boolean
  page?: number
  pageSize?: number
  sortBy?: 'assetTag' | 'name' | 'status' | 'criticality' | 'createdAt' | 'updatedAt'
  sortDescending?: boolean
}

// ---------------------------------------------------------------------------
// User administration
// ---------------------------------------------------------------------------

export const USER_STATUSES: UserStatus[] = ['PendingActivation', 'Active', 'Suspended', 'Deactivated']

export interface UserSummary {
  id: string
  email: string
  fullName: string
  jobTitle?: string
  employeeNumber?: string
  status: UserStatus
  primarySiteName?: string
  lastLoginAtUtc?: string
  createdAtUtc: string
  roles: string[]
}

export interface SiteSummary {
  id: string
  code: string
  name: string
}

export interface UserDetail {
  id: string
  email: string
  emailConfirmed: boolean
  firstName: string
  lastName: string
  fullName: string
  phoneNumber?: string
  jobTitle?: string
  employeeNumber?: string
  primarySiteId?: string
  primarySiteName?: string
  status: UserStatus
  lastLoginAtUtc?: string
  lockoutEndUtc?: string
  accessFailedCount: number
  createdAtUtc: string
  updatedAtUtc?: string
  roles: string[]
  permissions: string[]
  sites: SiteSummary[]
}

export interface UserProfileFields {
  firstName: string
  lastName: string
  phoneNumber?: string | null
  jobTitle?: string | null
  employeeNumber?: string | null
  primarySiteId?: string | null
  siteIds: string[]
}

export interface CreateUserRequest extends UserProfileFields {
  email: string
  /** Omit and the user sets their own through forgot-password. */
  password?: string | null
  roles: string[]
}

export type UpdateUserRequest = UserProfileFields

export interface UserSearchQuery {
  search?: string
  status?: UserStatus
  siteId?: string
  role?: string
  page?: number
  pageSize?: number
  sortBy?: 'name' | 'email' | 'createdAt' | 'lastLogin'
  sortDescending?: boolean
}

// ---------------------------------------------------------------------------
// Roles
// ---------------------------------------------------------------------------

export interface RoleSummary {
  id: string
  name: string
  description?: string
  isSystemRole: boolean
  userCount: number
  permissionCount: number
}

export interface RoleDetail {
  id: string
  name: string
  description?: string
  isSystemRole: boolean
  userCount: number
  createdAtUtc: string
  updatedAtUtc?: string
  permissions: string[]
}

export interface PermissionInfo {
  id: string
  name: string
  module: string
  description?: string
}

export interface PermissionModule {
  module: string
  permissions: PermissionInfo[]
}
