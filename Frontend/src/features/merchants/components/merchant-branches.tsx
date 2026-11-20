import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ChevronRight, GitBranch } from 'lucide-react'
import { Skeleton } from '@/components/ui/skeleton'
import { onboardingQueryOptions } from '../api'
import type { MerchantOnboarding } from '../onboarding'

type Branch = MerchantOnboarding['branches'][number]

const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
const terminalsOf = (b: Branch) => b.outlets.reduce((sum, o) => sum + o.terminals.length, 0)

/**
 * A merchant's branches, shown when its row is expanded on the Merchants page. Loaded only
 * when opened; each branch links to its detail page.
 */
export function MerchantBranches({ merchantId }: { merchantId: string }) {
  const { data, isPending } = useQuery(onboardingQueryOptions(merchantId))

  if (isPending) {
    return (
      <div className="flex flex-col gap-2 p-1">
        <Skeleton className="h-10 w-full" />
        <Skeleton className="h-10 w-3/4" />
      </div>
    )
  }
  // A failed background refresh keeps showing what was loaded; only a first load can fail here
  if (!data) {
    return <p className="px-1 py-2 text-sm text-danger">Couldn't load the branches. Try again.</p>
  }
  if (data.branches.length === 0) {
    return (
      <p className="flex items-center gap-2 px-1 py-2 text-sm text-muted">
        <GitBranch className="size-4" aria-hidden />
        {data.status === 'active'
          ? 'No branches recorded for this merchant.'
          : 'No branches yet. They are added in onboarding.'}
      </p>
    )
  }

  const outlets = data.branches.reduce((sum, b) => sum + b.outlets.length, 0)
  const terminals = data.branches.reduce((sum, b) => sum + terminalsOf(b), 0)

  return (
    <div className="flex flex-col gap-2">
      <p className="px-1 text-xs font-medium text-muted">
        {count(data.branches.length, 'branch', 'branches')}, {count(outlets, 'outlet', 'outlets')},{' '}
        {count(terminals, 'terminal', 'terminals')}
      </p>
      <ul className="overflow-hidden rounded-md border border-border bg-surface">
        {data.branches.map((branch) => (
          <li key={branch.id} className="border-b border-rule last:border-b-0">
            <Link
              to="/merchants/$merchantId/branches/$branchId"
              params={{ merchantId, branchId: branch.id }}
              className="flex items-center gap-4 px-4 py-2.5 hover:bg-accent/60 focus-visible:bg-accent/60"
            >
              <GitBranch className="size-4 shrink-0 text-primary" aria-hidden />
              <span className="min-w-0 flex-1">
                <span className="block truncate font-medium">{branch.name}</span>
                <span className="block text-xs text-muted">{branch.contactNumber}</span>
              </span>
              <span className="hidden text-sm text-muted sm:block">
                {count(branch.outlets.length, 'outlet', 'outlets')}
              </span>
              <span className="hidden w-24 text-sm text-muted sm:block">
                {count(terminalsOf(branch), 'terminal', 'terminals')}
              </span>
              <ChevronRight className="size-4 shrink-0 text-muted" aria-hidden />
            </Link>
          </li>
        ))}
      </ul>
    </div>
  )
}
