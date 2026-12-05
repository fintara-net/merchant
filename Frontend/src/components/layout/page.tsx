import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'

export interface BandFigure {
  label: string
  value: ReactNode
  /** Small line under the value, e.g. "+6.2% vs Oct" */
  note?: ReactNode
}

interface PageProps {
  title: string
  /** A line under the title, e.g. the bank's decision on a loan application */
  description?: ReactNode
  /** Violet (default), or green for good news such as a loan approval */
  tone?: 'brand' | 'success'
  /** Shown before the title, e.g. a tick for good news */
  icon?: ReactNode
  /** Headline totals shown across the band, like the top of a statement */
  figures?: BandFigure[]
  /** Six figures in one row on wide screens, instead of four per row */
  sixFigures?: boolean
  /** Control on the band's right edge, e.g. a period switch */
  bandAside?: ReactNode
  /** Page actions (Add, Export) on the toolbar above the content */
  actions?: ReactNode
  /** Filters or search on the left of the toolbar */
  toolbar?: ReactNode
  children?: ReactNode
  className?: string
  /** Set false when the content brings its own panels */
  panel?: boolean
  /** Content runs edge to edge in the panel (tables); otherwise it gets padding */
  flush?: boolean
}

/**
 * Every page opens with the violet band (title, headline totals),
 * followed by the white register panel that holds the page's content.
 */
export function Page({
  title,
  description,
  tone = 'brand',
  icon,
  figures,
  sixFigures = false,
  bandAside,
  actions,
  toolbar,
  children,
  className,
  panel = true,
  flush = false,
}: PageProps) {
  const hasToolbar = Boolean(actions || toolbar)
  return (
    <div className={cn('flex flex-col gap-4', className)}>
      <section
        aria-labelledby="page-title"
        className={cn(
          'rounded-lg px-5 py-4 sm:px-6 sm:py-5',
          tone === 'brand'
            ? 'bg-brand-gradient text-white shadow-[var(--primary-glow)] [&_:focus-visible]:outline-white'
            : 'bg-success-soft text-success ring-1 ring-success/25',
        )}
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="flex min-w-0 items-start gap-3">
            {icon && <span className="mt-1 shrink-0 [&_svg]:size-6">{icon}</span>}
            <div className="min-w-0">
              <h1 id="page-title" className="text-2xl font-semibold">
                {title}
              </h1>
              {description && (
                <p
                  className={cn(
                    'mt-1 max-w-3xl text-base',
                    tone === 'brand' ? 'text-white' : 'text-foreground',
                  )}
                >
                  {description}
                </p>
              )}
            </div>
          </div>
          {bandAside}
        </div>
        {figures && figures.length > 0 && (
          <dl
            className={cn(
              'mt-4 grid grid-cols-2 gap-y-4 border-t border-white/20 pt-4',
              sixFigures ? 'sm:grid-cols-3 xl:grid-cols-6' : 'lg:grid-cols-4',
            )}
          >
            {figures.map((f) => (
              <div
                key={f.label}
                className={cn(
                  'border-white/20 pr-4',
                  sixFigures
                    ? 'xl:border-l xl:pl-4 xl:first:border-l-0 xl:first:pl-0'
                    : 'lg:border-l lg:pl-4 lg:first:border-l-0 lg:first:pl-0',
                )}
              >
                <dt className="text-xs text-white">{f.label}</dt>
                <dd className="mt-0.5 text-xl font-semibold">{f.value}</dd>
                {f.note && <dd className="text-xs text-white">{f.note}</dd>}
              </div>
            ))}
          </dl>
        )}
      </section>

      {(hasToolbar || children) &&
        (panel ? (
          <section className="overflow-hidden rounded-lg border border-border bg-surface">
            {hasToolbar && (
              <div className="flex flex-wrap items-center gap-3 border-b border-border px-4 py-3">
                <div className="flex min-w-0 flex-1 basis-full flex-wrap items-center gap-2 sm:basis-auto">
                  {toolbar}
                </div>
                {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
              </div>
            )}
            {children && <div className={cn(!flush && 'p-4 sm:p-5')}>{children}</div>}
          </section>
        ) : (
          <>
            {hasToolbar && (
              <div className="flex flex-wrap items-center gap-3">
                <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2">{toolbar}</div>
                {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
              </div>
            )}
            {children}
          </>
        ))}
    </div>
  )
}
