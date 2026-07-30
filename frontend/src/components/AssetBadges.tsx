import type { AssetCriticality, AssetStatus, UserStatus } from '@/api/types'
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
