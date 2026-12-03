import { Package, Refrigerator, Smartphone, Tv } from 'lucide-react'
import { cn } from '@/lib/utils'

const ICONS = { mobiles: Smartphone, tv: Tv, appliances: Refrigerator } as const

/** A small tile with the product's photo, or its category icon when it has none */
export function ProductThumb({
  categorySlug,
  imageUrl,
  className,
}: {
  categorySlug: string
  imageUrl?: string
  className?: string
}) {
  if (imageUrl) {
    return (
      <img
        src={imageUrl}
        alt=""
        loading="lazy"
        className={cn(
          'size-8 shrink-0 rounded-md border border-border bg-white object-contain',
          className,
        )}
      />
    )
  }
  const Icon = ICONS[categorySlug as keyof typeof ICONS] ?? Package
  return (
    <span
      aria-hidden
      className={cn(
        'grid size-8 shrink-0 place-items-center rounded-md bg-primary-soft text-primary',
        className,
      )}
    >
      <Icon className="size-4" />
    </span>
  )
}
