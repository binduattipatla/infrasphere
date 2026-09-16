import type {
  AssetCriticality,
  AssetStatus,
  ContractStatus,
  InsuranceStanding,
  UserStatus,
  VendorStatus,
  WorkOrderPriority,
  WorkOrderStatus,
} from '@/api/types'
import { Badge, humanize } from './Ui'
import type { BadgeTone } from './Ui'

const STATUS_TONES: Record<AssetStatus, BadgeTone> = {
  Planned: 'info',
  InService: 'success',
  UnderMaintenance: 'warning',
  OutOfService: 'danger',
  Retired: 'neutral',
  Disposed: 'neutral',
}

const CRITICALITY_TONES: Record<AssetCriticality, BadgeTone> = {
  Low: 'neutral',
  Medium: 'info',
  High: 'warning',
  Critical: 'danger',
}

const USER_STATUS_TONES: Record<UserStatus, BadgeTone> = {
  PendingActivation: 'info',
  Active: 'success',
  Suspended: 'warning',
  Deactivated: 'neutral',
}

export function AssetStatusBadge({ status }: { status: AssetStatus }) {
  return <Badge tone={STATUS_TONES[status]}>{humanize(status)}</Badge>
}

export function CriticalityBadge({ criticality }: { criticality: AssetCriticality }) {
  return <Badge tone={CRITICALITY_TONES[criticality]}>{criticality}</Badge>
}

export function UserStatusBadge({ status }: { status: UserStatus }) {
  return <Badge tone={USER_STATUS_TONES[status]}>{humanize(status)}</Badge>
}

const WORK_ORDER_STATUS_TONES: Record<WorkOrderStatus, BadgeTone> = {
  Draft: 'neutral',
  Approved: 'info',
  Assigned: 'info',
  InProgress: 'warning',
  OnHold: 'warning',
  Completed: 'success',
  Verified: 'success',
  Closed: 'neutral',
  Cancelled: 'neutral',
}

const PRIORITY_TONES: Record<WorkOrderPriority, BadgeTone> = {
  Low: 'neutral',
  Medium: 'info',
  High: 'warning',
  Urgent: 'danger',
}

export function WorkOrderStatusBadge({ status }: { status: WorkOrderStatus }) {
  return <Badge tone={WORK_ORDER_STATUS_TONES[status]}>{humanize(status)}</Badge>
}

export function PriorityBadge({ priority }: { priority: WorkOrderPriority }) {
  return <Badge tone={PRIORITY_TONES[priority]}>{priority}</Badge>
}

const VENDOR_STATUS_TONES: Record<VendorStatus, BadgeTone> = {
  Prospective: 'info',
  Active: 'success',
  Suspended: 'warning',
  Inactive: 'neutral',
}

const INSURANCE_TONES: Record<InsuranceStanding, BadgeTone> = {
  Missing: 'danger',
  Valid: 'success',
  ExpiringSoon: 'warning',
  Expired: 'danger',
}

const CONTRACT_TONES: Record<ContractStatus, BadgeTone> = {
  Upcoming: 'info',
  Active: 'success',
  Expired: 'neutral',
  Terminated: 'danger',
}

export function VendorStatusBadge({ status }: { status: VendorStatus }) {
  return <Badge tone={VENDOR_STATUS_TONES[status]}>{status}</Badge>
}

export function InsuranceBadge({ standing }: { standing: InsuranceStanding }) {
  const label = standing === 'Missing' ? 'No insurance' : standing === 'ExpiringSoon' ? 'Insurance expiring' : `Insurance ${standing.toLowerCase()}`
  return <Badge tone={INSURANCE_TONES[standing]}>{label}</Badge>
}

export function ContractStatusBadge({ status }: { status: ContractStatus }) {
  return <Badge tone={CONTRACT_TONES[status]}>{status}</Badge>
}
