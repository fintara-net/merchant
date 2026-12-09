import { MapPin } from 'lucide-react'
import { Select } from '@/components/ui/select'
import { cn } from '@/lib/utils'
import { placeFilterOf, usePlaces } from '../places'

export interface PlaceFilterValue {
  branch?: string
  outlet?: string
}

/**
 * Branch and outlet dropdowns for a list. Merchant-wide users pick any branch and outlet; a branch
 * manager picks among their outlets; an outlet manager sees where they are, with nothing to pick.
 * Renders nothing for merchants without branches (and for Fintara until a merchant is chosen).
 * Only narrows the screen: the server applies the same limits whatever is sent.
 */
export function PlaceFilter({
  value,
  onChange,
  merchantId,
  enabled = true,
  className,
}: {
  value: PlaceFilterValue
  onChange: (patch: PlaceFilterValue) => void
  /** Fintara: whose branches. Merchant users always get their own. */
  merchantId?: string
  /** False where the user can't have places (banks, Fintara without a merchant) */
  enabled?: boolean
  className?: string
}) {
  const places = usePlaces(merchantId, enabled)
  const options = placeFilterOf(enabled ? places : undefined, value.branch)
  if (!options.showBranch && !options.showOutlet && !options.fixed) return null

  return (
    <>
      {options.fixed && (
        <span className={cn('inline-flex items-center gap-1.5 text-sm text-muted', className)}>
          <MapPin className="size-4 text-primary" aria-hidden />
          <span className="truncate">{options.fixed}</span>
        </span>
      )}
      {options.showBranch && (
        <Select
          aria-label="Branch"
          className={cn('sm:w-44', className)}
          value={value.branch ?? ''}
          // A new branch drops an outlet that isn't in it
          onChange={(e) => onChange({ branch: e.target.value || undefined, outlet: undefined })}
        >
          <option value="">All branches</option>
          {options.branches.map((b) => (
            <option key={b.id} value={b.id}>
              {b.name}
            </option>
          ))}
        </Select>
      )}
      {options.showOutlet && (
        <Select
          aria-label="Outlet"
          className={cn('sm:w-44', className)}
          value={value.outlet ?? ''}
          onChange={(e) => onChange({ branch: value.branch, outlet: e.target.value || undefined })}
        >
          <option value="">All outlets</option>
          {options.outlets.map((o) => (
            <option key={o.id} value={o.id}>
              {o.name}
            </option>
          ))}
        </Select>
      )}
    </>
  )
}
