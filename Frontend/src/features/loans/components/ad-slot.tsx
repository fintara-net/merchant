import { Skeleton } from '@/components/ui/skeleton'

/**
 * Space for adverts while the customer waits for the bank. Placeholder blocks for now: a banner
 * and two tiles, to be replaced with real ads later.
 */
export function AdSlot() {
  return (
    <section
      aria-hidden
      className="mx-auto mt-4 grid w-full max-w-3xl gap-3 rounded-lg border border-border bg-surface p-4 sm:grid-cols-[2fr_1fr]"
    >
      <Skeleton className="h-44 rounded-xl" />
      <div className="grid gap-3">
        <Skeleton className="h-[5.1rem] rounded-xl" />
        <Skeleton className="h-[5.1rem] rounded-xl" />
      </div>
    </section>
  )
}
