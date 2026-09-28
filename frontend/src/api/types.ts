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

// ---------------------------------------------------------------------------
// Maintenance
// ---------------------------------------------------------------------------

export const WORK_ORDER_STATUSES = [
  'Draft',
  'Approved',
  'Assigned',
  'InProgress',
  'OnHold',
  'Completed',
  'Verified',
  'Closed',
  'Cancelled',
] as const
export type WorkOrderStatus = (typeof WORK_ORDER_STATUSES)[number]

export const WORK_ORDER_PRIORITIES = ['Low', 'Medium', 'High', 'Urgent'] as const
export type WorkOrderPriority = (typeof WORK_ORDER_PRIORITIES)[number]

export const WORK_ORDER_TYPES = ['Reactive', 'Preventive', 'Corrective', 'Inspection'] as const
export type WorkOrderType = (typeof WORK_ORDER_TYPES)[number]

export type WorkOrderAction =
  | 'Approve'
  | 'Reject'
  | 'Assign'
  | 'Start'
  | 'Hold'
  | 'Resume'
  | 'Complete'
  | 'Verify'
  | 'Reopen'
  | 'Close'
  | 'Cancel'

export type WorkOrderLogType = 'Note' | 'Labour' | 'Part' | 'StatusChange' | 'Assignment'

export const RECURRENCE_UNITS = ['Day', 'Week', 'Month', 'Year'] as const
export type RecurrenceUnit = (typeof RECURRENCE_UNITS)[number]

export interface WorkOrderSummary {
  id: string
  reference: string
  title: string
  type: WorkOrderType
  priority: WorkOrderPriority
  status: WorkOrderStatus
  siteId: string
  siteCode: string
  assetId?: string
  assetTag?: string
  assetName?: string
  locationName?: string
  assignedToUserId?: string
  assignedToName?: string
  assignedVendorId?: string
  assignedVendorName?: string
  dueAtUtc?: string
  isOverdue: boolean
  createdAtUtc: string
}

export interface WorkOrderTask {
  id: string
  sequence: number
  description: string
  isDone: boolean
  doneAtUtc?: string
}

export interface WorkOrderLog {
  id: number
  type: WorkOrderLogType
  createdAtUtc: string
  actorEmail?: string
  notes?: string
  labourMinutes?: number
  partDescription?: string
  quantity?: number
  unitCost?: number
  cost?: number
  fromStatus?: WorkOrderStatus
  toStatus?: WorkOrderStatus
}

export interface WorkOrderApproval {
  id: string
  decision: 'Approved' | 'Rejected'
  amount?: number
  notes?: string
  actorEmail?: string
  decidedAtUtc: string
}

export interface WorkOrderDetail extends Omit<WorkOrderSummary, 'siteCode' | 'locationName'> {
  description?: string
  siteCode: string
  siteName: string
  locationId?: string
  locationPath?: string
  requestedByName?: string
  estimatedCost?: number
  currencyCode?: string
  actualCost: number
  labourMinutes: number
  maintenancePlanId?: string
  maintenancePlanName?: string
  plannedFor?: string
  serviceRequestId?: string
  approvedAtUtc?: string
  assignedAtUtc?: string
  startedAtUtc?: string
  completedAtUtc?: string
  completionNotes?: string
  verifiedAtUtc?: string
  closedAtUtc?: string
  cancelledAtUtc?: string
  cancellationReason?: string
  requiresApproval: boolean
  updatedAtUtc?: string
  version: number
  tasks: WorkOrderTask[]
  logs: WorkOrderLog[]
  approvals: WorkOrderApproval[]
  /** What the caller may do next. The page offers these and nothing else. */
  availableActions: WorkOrderAction[]
  canLogWork: boolean
}

export interface CreateWorkOrderRequest {
  title: string
  description?: string | null
  type: WorkOrderType
  priority: WorkOrderPriority
  siteId: string
  assetId?: string | null
  locationId?: string | null
  dueAtUtc?: string | null
  estimatedCost?: number | null
  currencyCode?: string | null
  serviceRequestId?: string | null
}

export interface UpdateWorkOrderRequest {
  title: string
  description?: string | null
  priority: WorkOrderPriority
  dueAtUtc?: string | null
  estimatedCost?: number | null
  currencyCode?: string | null
  version: number
}

export interface WorkOrderActionRequest {
  notes?: string | null
  assigneeUserId?: string | null
  vendorId?: string | null
}

export interface AddWorkOrderLogRequest {
  type: 'Note' | 'Labour' | 'Part'
  notes?: string | null
  labourMinutes?: number | null
  partDescription?: string | null
  quantity?: number | null
  unitCost?: number | null
  cost?: number | null
}

export interface WorkOrderSearchQuery {
  search?: string
  siteId?: string
  assetId?: string
  status?: WorkOrderStatus
  priority?: WorkOrderPriority
  type?: WorkOrderType
  assignedToMe?: boolean
  overdueOnly?: boolean
  includeClosed?: boolean
  page?: number
  pageSize?: number
  sortBy?: 'number' | 'dueAt' | 'priority' | 'status' | 'createdAt'
  sortDescending?: boolean
}

export interface Assignee {
  id: string
  fullName: string
  email: string
  jobTitle?: string
  openWorkOrders: number
}

export interface MaintenancePlan {
  id: string
  name: string
  instructions?: string
  siteId: string
  siteCode: string
  assetId?: string
  assetTag?: string
  categoryId?: string
  categoryName?: string
  intervalUnit: RecurrenceUnit
  intervalValue: number
  nextDueOn: string
  leadDays: number
  priority: WorkOrderPriority
  estimatedMinutes?: number
  isActive: boolean
  lastGeneratedAtUtc?: string
  tasks: string[]
}

export interface MaintenancePlanFields {
  name: string
  instructions?: string | null
  intervalUnit: RecurrenceUnit
  intervalValue: number
  nextDueOn: string
  leadDays: number
  priority: WorkOrderPriority
  estimatedMinutes?: number | null
  tasks: string[]
}

export interface CreateMaintenancePlanRequest extends MaintenancePlanFields {
  siteId: string
  assetId?: string | null
  categoryId?: string | null
}

export interface UpdateMaintenancePlanRequest extends MaintenancePlanFields {
  isActive: boolean
}

export interface PpmGenerationResult {
  plansProcessed: number
  workOrdersCreated: number
  dueDatesSkipped: number
}

// ---------------------------------------------------------------------------
// Vendors
// ---------------------------------------------------------------------------

export const VENDOR_STATUSES = ['Prospective', 'Active', 'Suspended', 'Inactive'] as const
export type VendorStatus = (typeof VENDOR_STATUSES)[number]

export type InsuranceStanding = 'Missing' | 'Valid' | 'ExpiringSoon' | 'Expired'
export type ContractStatus = 'Upcoming' | 'Active' | 'Expired' | 'Terminated'

export interface VendorSummary {
  id: string
  code: string
  name: string
  trade?: string
  status: VendorStatus
  email?: string
  phone?: string
  insuranceExpiresOn?: string
  insurance: InsuranceStanding
  activeContracts: number
  openWorkOrders: number
  latestOverallScore?: number
}

export interface VendorContact {
  id: string
  name: string
  email?: string
  phone?: string
  jobTitle?: string
  isPrimary: boolean
  userId?: string
  userEmail?: string
}

export interface ServiceLevel {
  priority: WorkOrderPriority
  responseMinutes: number
  resolutionMinutes: number
}

export interface Contract {
  id: string
  vendorId: string
  vendorName: string
  reference: string
  title: string
  scope?: string
  siteId?: string
  siteCode?: string
  startsOn: string
  endsOn: string
  renewalNoticeDays: number
  value?: number
  currencyCode?: string
  status: ContractStatus
  renewalDue: boolean
  terminatedAtUtc?: string
  terminationReason?: string
  serviceLevels: ServiceLevel[]
}

export interface VendorEvaluation {
  id: string
  periodStart: string
  periodEnd: string
  qualityScore: number
  timelinessScore: number
  costScore: number
  safetyScore: number
  overallScore: number
  comments?: string
  workOrdersCompleted: number
  workOrdersOnTime: number
  actorEmail?: string
  evaluatedAtUtc: string
}

export interface VendorDetail {
  id: string
  code: string
  name: string
  trade?: string
  status: VendorStatus
  email?: string
  phone?: string
  website?: string
  addressLine1?: string
  city?: string
  country?: string
  taxNumber?: string
  insuranceProvider?: string
  insurancePolicyNumber?: string
  insuranceExpiresOn?: string
  insurance: InsuranceStanding
  notes?: string
  canTakeWork: boolean
  cannotTakeWorkReason?: string
  createdAtUtc: string
  updatedAtUtc?: string
  contacts: VendorContact[]
  contracts: Contract[]
  evaluations: VendorEvaluation[]
}

export interface VendorFields {
  name: string
  trade?: string | null
  email?: string | null
  phone?: string | null
  website?: string | null
  addressLine1?: string | null
  city?: string | null
  country?: string | null
  taxNumber?: string | null
  insuranceProvider?: string | null
  insurancePolicyNumber?: string | null
  insuranceExpiresOn?: string | null
  notes?: string | null
}

export interface VendorContactRequest {
  name: string
  email?: string | null
  phone?: string | null
  jobTitle?: string | null
  isPrimary: boolean
  userId?: string | null
}

export interface ContractFields {
  title: string
  scope?: string | null
  siteId?: string | null
  startsOn: string
  endsOn: string
  renewalNoticeDays: number
  value?: number | null
  currencyCode?: string | null
  serviceLevels: ServiceLevel[]
}

export interface VendorPerformance {
  from: string
  to: string
  workOrdersAssigned: number
  workOrdersCompleted: number
  workOrdersOnTime: number
  onTimePercent?: number
  averageResponseMinutes?: number
  averageResolutionMinutes?: number
  openWorkOrders: number
}

export interface AssignableVendor {
  id: string
  code: string
  name: string
  trade?: string
}

export interface VendorSearchQuery {
  search?: string
  status?: VendorStatus
  trade?: string
  insuranceExpiringWithinDays?: number
  page?: number
  pageSize?: number
  sortBy?: 'name' | 'code' | 'insuranceExpiresOn'
  sortDescending?: boolean
}

// ---------------------------------------------------------------------------
// Helpdesk
// ---------------------------------------------------------------------------

export const SERVICE_REQUEST_STATUSES = [
  'New',
  'Assigned',
  'InProgress',
  'AwaitingRequester',
  'AwaitingParts',
  'Resolved',
  'Closed',
  'Cancelled',
] as const
export type ServiceRequestStatus = (typeof SERVICE_REQUEST_STATUSES)[number]

export type ServiceRequestAction =
  | 'Assign'
  | 'Start'
  | 'AwaitRequester'
  | 'AwaitParts'
  | 'Resume'
  | 'Resolve'
  | 'Reopen'
  | 'Close'
  | 'Cancel'

export interface ServiceRequestSummary {
  id: string
  reference: string
  title: string
  status: ServiceRequestStatus
  priority: WorkOrderPriority
  categoryName: string
  siteId: string
  siteCode: string
  locationName?: string
  requesterName?: string
  assignedToUserId?: string
  assignedToName?: string
  createdAtUtc: string
  resolutionDueAtUtc?: string
  isPaused: boolean
  isResponseBreached: boolean
  isResolutionBreached: boolean
}

export interface RequestComment {
  id: string
  authorName?: string
  actorEmail?: string
  body: string
  isInternal: boolean
  fromRequester: boolean
  createdAtUtc: string
}

export interface ServiceRequestDetail {
  id: string
  reference: string
  title: string
  description?: string
  status: ServiceRequestStatus
  priority: WorkOrderPriority
  categoryId: string
  categoryName: string
  siteId: string
  siteCode: string
  siteName: string
  locationId?: string
  locationPath?: string
  assetId?: string
  assetTag?: string
  assetName?: string
  requesterUserId?: string
  requesterName?: string
  requesterEmail?: string
  assignedToUserId?: string
  assignedToName?: string
  responseTargetMinutes?: number
  resolutionTargetMinutes?: number
  responseDueAtUtc?: string
  resolutionDueAtUtc?: string
  firstRespondedAtUtc?: string
  resolvedAtUtc?: string
  resolutionNotes?: string
  closedAtUtc?: string
  cancelledAtUtc?: string
  pausedMinutes: number
  isPaused: boolean
  elapsedActiveMinutes: number
  isResponseBreached: boolean
  isResolutionBreached: boolean
  workOrderId?: string
  workOrderReference?: string
  workOrderStatus?: WorkOrderStatus
  satisfactionRating?: number
  satisfactionComment?: string
  createdAtUtc: string
  version: number
  comments: RequestComment[]
  availableActions: ServiceRequestAction[]
  canComment: boolean
  canCommentInternally: boolean
  canRate: boolean
  canEscalate: boolean
}

export interface CreateServiceRequestRequest {
  title: string
  description?: string | null
  siteId: string
  locationId?: string | null
  assetId?: string | null
  categoryId: string
  priority?: WorkOrderPriority | null
}

export interface ServiceRequestSearchQuery {
  search?: string
  siteId?: string
  status?: ServiceRequestStatus
  priority?: WorkOrderPriority
  categoryId?: string
  assignedToMe?: boolean
  unassigned?: boolean
  breachedOnly?: boolean
  includeClosed?: boolean
  page?: number
  pageSize?: number
  sortBy?: 'number' | 'createdAt' | 'priority' | 'status' | 'resolutionDue'
  sortDescending?: boolean
}

export interface RequestCategory {
  id: string
  code: string
  name: string
  description?: string
  defaultPriority: WorkOrderPriority
  isActive: boolean
}

export interface SlaPolicy {
  id: string
  categoryId?: string
  categoryName?: string
  priority: WorkOrderPriority
  responseMinutes: number
  resolutionMinutes: number
}

export interface NamedOption {
  id: string
  code: string
  name: string
}

// ---------------------------------------------------------------------------
// Compliance
// ---------------------------------------------------------------------------

export const ATTESTATION_OUTCOMES = ['Pass', 'PassWithObservations', 'Fail'] as const
export type AttestationOutcome = (typeof ATTESTATION_OUTCOMES)[number]

export const COMPLIANCE_STATUSES = ['Compliant', 'DueSoon', 'Overdue', 'NonCompliant', 'Inactive'] as const
export type ComplianceStatus = (typeof COMPLIANCE_STATUSES)[number]

export interface ObligationSummary {
  id: string
  code: string
  title: string
  regime: string
  siteId: string
  siteCode: string
  assetId?: string
  assetTag?: string
  ownerName?: string
  intervalUnit: RecurrenceUnit
  intervalValue: number
  nextDueOn: string
  lastOutcome?: AttestationOutcome
  lastPerformedOn?: string
  status: ComplianceStatus
}

export interface Attestation {
  id: string
  performedOn: string
  outcome: AttestationOutcome
  performedBy?: string
  evidenceReference?: string
  notes?: string
  workOrderId?: string
  workOrderReference?: string
  actorEmail?: string
  attestedAtUtc: string
}

export interface ObligationDetail extends ObligationSummary {
  description?: string
  reference?: string
  siteName: string
  assetName?: string
  ownerUserId?: string
  isActive: boolean
  attestations: Attestation[]
}

export interface ObligationFields {
  title: string
  description?: string | null
  regime: string
  reference?: string | null
  assetId?: string | null
  ownerUserId?: string | null
  intervalUnit: RecurrenceUnit
  intervalValue: number
  nextDueOn: string
}

export interface ComplianceCounts {
  total: number
  compliant: number
  dueSoon: number
  overdue: number
  nonCompliant: number
  compliancePercent?: number
}

export interface ComplianceSummary {
  overall: ComplianceCounts
  sites: Array<{ siteId: string; siteCode: string; siteName: string; counts: ComplianceCounts }>
  regimes: Record<string, ComplianceCounts>
}

export interface AuditLogEntry {
  id: number
  occurredAtUtc: string
  actorEmail?: string
  eventType: string
  entityType?: string
  entityId?: string
  succeeded: boolean
  ipAddress?: string
  details?: string
}

// ---------------------------------------------------------------------------
// Space
// ---------------------------------------------------------------------------

export const WORKSPACE_TYPES = ['Desk', 'Office', 'MeetingRoom', 'Collaboration', 'Other'] as const
export type WorkspaceType = (typeof WORKSPACE_TYPES)[number]

export interface SpaceAllocation {
  id: string
  workspaceId: string
  userId?: string
  userName?: string
  team?: string
  startsOn: string
  endsOn?: string
  notes?: string
}

export interface Workspace {
  id: string
  siteId: string
  siteCode: string
  locationId: string
  locationPath: string
  code: string
  name: string
  type: WorkspaceType
  capacity: number
  isActive: boolean
  currentAllocations: SpaceAllocation[]
}

export interface LocationUtilisation {
  locationId: string
  locationPath: string
  locationName: string
  workspaces: number
  capacity: number
  allocatedWorkspaces: number
  readings: number
  averageOccupants?: number
  peakOccupants?: number
  averageUtilisationPercent?: number
  peakUtilisationPercent?: number
}

export interface Utilisation {
  siteId: string
  from: string
  to: string
  capacity: number
  workspaces: number
  allocatedWorkspaces: number
  allocationPercent?: number
  locations: LocationUtilisation[]
}
