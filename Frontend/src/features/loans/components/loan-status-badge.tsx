import { Badge } from '@/components/ui/badge'
import { LOAN_STATUS_LABELS, LOAN_STATUS_TONES } from '../labels'
import type { LoanStatus } from '../types'

export function LoanStatusBadge({ status }: { status: LoanStatus }) {
  return <Badge tone={LOAN_STATUS_TONES[status]}>{LOAN_STATUS_LABELS[status]}</Badge>
}
