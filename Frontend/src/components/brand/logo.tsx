import onebnplLogo from '@/assets/brand/onebnpl-plus-logo.png'
import onebnplMark from '@/assets/brand/onebnpl-plus-mark.png'
import { BRAND } from '@/config/brand'
import { cn } from '@/lib/utils'

/**
 * The OneBNPL Plus logo, for white surfaces (its violet "BNPL" disappears on the violet gradient).
 * `compact` is the square E+ icon (also the favicon), for the icon-only sidebar. The size comes
 * from `className` (e.g. "h-3") when it isn't the sidebar or sign-in size.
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
        width={128}
        height={128}
        className={cn('size-10 shrink-0', className)}
      />
    )
  }
  return (
    <img
      src={onebnplLogo}
      alt={BRAND.name}
      width={904}
      height={120}
      // The "+" fills the image's top fifth, so the words sit below its middle: lifting the
      // image by 10% of its height centres the words wherever the logo is centred
      className={cn(large ? 'h-6' : 'h-5', 'w-auto -translate-y-[10%]', className)}
    />
  )
}
