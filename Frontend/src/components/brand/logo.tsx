import onebnplLogo from '@/assets/brand/onebnpl-logo.png'
import { BRAND } from '@/config/brand'
import { cn } from '@/lib/utils'

/**
 * The OneBNPL logo, for white surfaces (its violet "BNPL" disappears on the violet gradient).
 * `compact` is the square "1" mark for the icon-only sidebar. It's a grid that centres the "1", so
 * hide or show it with `hidden` / `grid`, not another display.
 */
export function Logo({
  className,
  compact = false,
  large = false,
}: {
  className?: string
  compact?: boolean
  /** Bigger, for the sign-in screens */
  large?: boolean
}) {
  if (compact) {
    return (
      <span
        className={cn(
          'grid size-8 shrink-0 place-items-center rounded-md bg-brand-gradient text-base font-extrabold text-white',
          className,
        )}
      >
        <span aria-hidden>1</span>
        <span className="sr-only">{BRAND.name}</span>
      </span>
    )
  }
  return (
    <img
      src={onebnplLogo}
      alt={BRAND.name}
      width={906}
      height={96}
      className={cn(large ? 'h-6 w-auto' : 'h-5 w-auto', className)}
    />
  )
}
