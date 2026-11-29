import { Badge } from '@/components/ui/badge'
import { REWARD_STATUS_LABELS, type RewardStatus } from '../schemas'

const TONES = {
  succeeded: 'success',
  failed: 'danger',
  unknown: 'warning',
  pending: 'neutral',
} as const satisfies Record<RewardStatus, 'success' | 'danger' | 'warning' | 'neutral'>

export function RewardStatusBadge({ status }: { status: RewardStatus }) {
  return <Badge tone={TONES[status]}>{REWARD_STATUS_LABELS[status]}</Badge>
}
