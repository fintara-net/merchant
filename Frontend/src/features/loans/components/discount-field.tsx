import { Input, Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { cn } from '@/lib/utils'
import { rs, type DiscountKind } from '../format'

const KINDS: { value: DiscountKind; label: string }[] = [
  { value: 'amount', label: 'Amount (Rs.)' },
  { value: 'percent', label: 'Percentage (%)' },
]

/**
 * No discount, a flat amount or a percentage of the MRP, chosen from a list, with the figure beside
 * it. What it comes to (or why it can't be used) shows underneath.
 */
export function DiscountField({
  enabled,
  onEnabledChange,
  kind,
  onKindChange,
  text,
  onTextChange,
  paisa,
  error,
}: {
  enabled: boolean
  onEnabledChange: (enabled: boolean) => void
  kind: DiscountKind
  onKindChange: (kind: DiscountKind) => void
  text: string
  onTextChange: (text: string) => void
  /** What the discount comes to, in paisa */
  paisa: number
  error: string | null
}) {
  const hint =
    kind === 'percent' && paisa > 0
      ? `${rs(paisa)} off the MRP for this sale.`
      : 'Any discount on the MRP for this sale.'
  return (
    <div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <Label htmlFor="loan-discount-kind">Discount</Label>
        <div className="w-48">
          <Select
            id="loan-discount-kind"
            value={enabled ? kind : 'none'}
            onChange={(e) => {
              const next = KINDS.find((k) => k.value === e.target.value)
              onEnabledChange(Boolean(next))
              if (next) onKindChange(next.value)
            }}
          >
            <option value="none">No discount</option>
            {KINDS.map((k) => (
              <option key={k.value} value={k.value}>
                {k.label}
              </option>
            ))}
          </Select>
        </div>
        {enabled && (
          <div className="flex items-center gap-2">
            <Label htmlFor="loan-discount" className="sr-only">
              {kind === 'percent' ? 'Discount percentage' : 'Discount amount'}
            </Label>
            <Input
              id="loan-discount"
              inputMode="decimal"
              placeholder={kind === 'percent' ? '0.00 %' : '0.00'}
              autoComplete="off"
              autoFocus
              className="w-32"
              value={text}
              aria-invalid={error ? true : undefined}
              aria-describedby="loan-discount-help"
              // Up to 2 decimals, for rupees and for a percentage
              onChange={(e) => {
                const v = e.target.value.replace(/[^\d.]/g, '')
                if (/^\d*(\.\d{0,2})?$/.test(v)) onTextChange(v)
              }}
            />
          </div>
        )}
      </div>
      {enabled && (
        <p
          id="loan-discount-help"
          className={cn('mt-1 text-xs', error ? 'font-medium text-danger' : 'text-muted')}
        >
          {error ?? hint}
        </p>
      )}
    </div>
  )
}
