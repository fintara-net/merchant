import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'

/**
 * Space for adverts while the customer waits for the bank. Placeholder blocks for now: a banner
 * and two tiles that fill the height they're given, to be replaced with real ads later.
 */
export function AdSlot({ className }: { className?: string }) {
  return (
    <section
      aria-hidden
      className={cn(
        'grid min-h-0 w-full gap-3 rounded-lg border border-border bg-surface p-4 sm:grid-cols-[2fr_1fr]',
        className,
      )}
    >
      <Skeleton className="h-full min-h-24 rounded-xl" />
      <div className="hidden min-h-0 grid-rows-2 gap-3 sm:grid">
        <Skeleton className="h-full rounded-xl" />
        <Skeleton className="h-full rounded-xl" />
      </div>
    </section>
  )
}
