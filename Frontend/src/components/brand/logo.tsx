import onebnplLogo from '@/assets/brand/onebnpl-logo.png'
import onebnplMark from '@/assets/brand/onebnpl-mark.png'
import { BRAND } from '@/config/brand'
import { cn } from '@/lib/utils'

/**
 * The OneBNPL logo, for white surfaces (its violet "BNPL" disappears on the violet gradient).
 * `compact` is the same logo stacked on two lines ("ONE" over "BNPL"), for the icon-only sidebar.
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
      <img
        src={onebnplMark}
        alt={BRAND.name}
        width={160}
        height={67}
        className={cn('h-auto w-11 shrink-0', className)}
      />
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
