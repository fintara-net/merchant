import { Package, Refrigerator, Smartphone, Tv } from 'lucide-react'
import { cn } from '@/lib/utils'

const ICONS = { mobiles: Smartphone, tv: Tv, appliances: Refrigerator } as const

/** A small tile with the product's category icon, for product lists (no product photos yet) */
export function ProductThumb({
  categorySlug,
  className,
}: {
  categorySlug: string
  className?: string
}) {
  const Icon = ICONS[categorySlug as keyof typeof ICONS] ?? Package
  return (
    <span
      aria-hidden
      className={cn(
        'grid size-8 place-items-center rounded-md bg-primary-soft text-primary',
        className,
      )}
    >
      <Icon className="size-4" />
    </span>
  )
}
