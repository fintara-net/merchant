import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'

/** A step's panel. `narrow` centres a single task, like the code or a receipt. */
export function StepCard({
  narrow = false,
  children,
  footer,
  className,
}: {
  narrow?: boolean
  children: ReactNode
  /** Action row along the bottom edge */
  footer?: ReactNode
  /** e.g. a wider max-width for one step */
  className?: string
}) {
  return (
    <section
      className={cn(
        'overflow-hidden rounded-lg border border-border bg-surface',
        narrow && 'mx-auto w-full max-w-xl',
        className,
      )}
    >
      <div
        className={cn(
          'p-5 sm:p-6 print:p-0',
          narrow && 'flex flex-col items-center gap-3 text-center print:gap-1.5',
        )}
      >
        {children}
      </div>
      {footer && (
        <div className="flex flex-wrap items-center gap-3 border-t border-border bg-surface-sunken px-5 py-3 sm:px-6">
          {footer}
        </div>
      )}
    </section>
  )
}

const BADGE_TONES = {
  brand: 'bg-brand-gradient text-white',
  success: 'bg-success-soft text-success',
  danger: 'bg-danger-soft text-danger',
} as const

/** The round icon at the top of a centred step */
export function StepIcon({
  tone = 'brand',
  children,
}: {
  tone?: keyof typeof BADGE_TONES
  children: ReactNode
}) {
  return (
    <span
      aria-hidden
      className={cn(
        'grid size-14 place-items-center rounded-full [&_svg]:size-7',
        BADGE_TONES[tone],
      )}
    >
      {children}
    </span>
  )
}

/** Label and value pairs, like a receipt */
export function Receipt({ rows }: { rows: { label: string; value: ReactNode; sub?: boolean }[] }) {
  return (
    <dl className="w-full divide-y divide-rule rounded-md border border-border text-left text-sm">
      {rows.map((row) => (
        <div
          key={row.label}
          className={cn(
            'flex items-baseline justify-between gap-4 px-4 py-2',
            row.sub && 'pl-8 text-muted',
          )}
        >
          <dt className={cn(!row.sub && 'text-muted')}>{row.label}</dt>
          <dd className="text-right font-medium tabular-nums">{row.value}</dd>
        </div>
      ))}
    </dl>
  )
}

/** A short coloured message inside a step */
export function Notice({
  tone = 'info',
  children,
}: {
  tone?: 'info' | 'warning' | 'danger' | 'success'
  children: ReactNode
}) {
  return (
    <p
      role={tone === 'danger' ? 'alert' : undefined}
      className={cn(
        'w-full rounded-md px-3 py-2 text-left text-sm',
        tone === 'info' && 'border-l-4 border-primary bg-surface-sunken text-foreground',
        tone === 'warning' && 'bg-warning-soft text-warning',
        tone === 'danger' && 'bg-danger-soft text-danger',
        tone === 'success' && 'bg-success-soft text-success',
      )}
    >
      {children}
    </p>
  )
}

/** A numbered section heading, as in the LOS form */
export function NumberedHeading({ n, children }: { n: number; children: ReactNode }) {
  return (
    <div className="mb-4 flex items-center gap-3">
      <span
        aria-hidden
        className="grid size-7 shrink-0 place-items-center rounded-full bg-brand-gradient text-sm font-semibold text-white"
      >
        {n}
      </span>
      <h2 className="text-base font-semibold">{children}</h2>
    </div>
  )
}
