import { Checkbox } from '@/components/ui/checkbox'
import { Input, Label } from '@/components/ui/input'
import { Segmented } from '@/components/ui/segmented'
import { cn } from '@/lib/utils'
import { rs, type DiscountKind } from '../format'

const KINDS: { value: DiscountKind; label: string }[] = [
  { value: 'amount', label: 'Rs.' },
  { value: 'percent', label: '%' },
]

/**
 * "Add a discount", then a flat amount or a percentage of the MRP, all on one line. The amount it
 * comes to (or why it can't be used) shows underneath.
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
        <label className="flex h-9 cursor-pointer items-center gap-2 text-sm font-medium">
          <Checkbox checked={enabled} onChange={(e) => onEnabledChange(e.target.checked)} />
          Add a discount
        </label>
        {enabled && (
          <div className="flex items-center gap-2">
            <Label htmlFor="loan-discount" className="sr-only">
              Discount
            </Label>
            <Segmented label="Discount as" options={KINDS} value={kind} onChange={onKindChange} />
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
