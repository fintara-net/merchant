import { Badge } from '@/components/ui/badge'

/** A VCC sale: down payment by QR, EMIs paid by the VCC */
export function VccBadge() {
  return (
    <Badge tone="brand" title="Paid by Fonepay VCC">
      Fonepay VCC
    </Badge>
  )
}
