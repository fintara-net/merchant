import { Badge } from '@/components/ui/badge'

/** The loan was sold without the phone's IMEI; the store pays Fintara's commission directly */
export function NoImeiBadge() {
  return (
    <Badge tone="warning" title="Sold without the IMEI: the store pays the commission directly">
      No IMEI
    </Badge>
  )
}
