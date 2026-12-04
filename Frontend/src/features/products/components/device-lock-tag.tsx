import { Lock } from 'lucide-react'
import { Badge } from '@/components/ui/badge'

/** The phone can be locked if the customer misses EMIs */
export function DeviceLockTag() {
  return (
    <Badge
      tone="brand"
      className="inline-flex items-center gap-1"
      title="Can be locked if the customer misses EMIs (needs its IMEI)"
    >
      <Lock aria-hidden className="size-3" />
      Lock
    </Badge>
  )
}
