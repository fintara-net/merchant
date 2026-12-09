import { useQuery } from '@tanstack/react-query'
import { ChevronDown, ChevronRight, ExternalLink, Store, Users } from 'lucide-react'
import { useState } from 'react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import { merchantGroupsQueryOptions, usersQueryOptions, type MerchantGroup } from '../api'
import { UsersTable, type UserActions } from './users-table'

const PAGE_SIZE = 10

const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

interface MerchantUserGroupsProps {
  selected: ReadonlySet<string>
  onSelectedChange: (selected: Set<string>) => void
  /** Omit to hide the row actions (the signed-in user can't manage users) */
  actions?: UserActions
  currentUserId?: string
  /** Opens User Management filtered to one merchant (with its Branch and Outlet filters) */
  onOpenAll: (merchantId: string) => void
}

/**
 * Merchant users on Fintara's User Management, one row per merchant like the Merchants page:
 * the arrow opens that merchant's users, loaded only when opened.
 */
export function MerchantUserGroups({
  selected,
  onSelectedChange,
  actions,
  currentUserId,
  onOpenAll,
}: MerchantUserGroupsProps) {
  const { data: groups, isPending, isError, refetch } = useQuery(merchantGroupsQueryOptions)
  // Merchants whose users are showing
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(new Set())
  const toggle = (id: string) =>
    setExpanded((open) => {
      const next = new Set(open)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })

  if (isPending) {
    return (
      <div className="flex flex-col gap-2 p-4">
        <Skeleton className="h-10 w-full" />
        <Skeleton className="h-10 w-full" />
      </div>
    )
  }
  // A failed background refresh keeps showing what was loaded; only a first load can fail here
  if (isError && !groups) {
    return (
      <EmptyState
        icon={<Store />}
        title="Couldn't load the merchants"
        description="Check your connection, then try again."
        action={
          <Button variant="outline" onClick={() => void refetch()}>
            Try again
          </Button>
        }
      />
    )
  }
  if (groups.length === 0) {
    return (
      <EmptyState
        icon={<Store />}
        title="No merchants yet"
        description="Users can be added to a merchant once its onboarding is approved."
      />
    )
  }

  return (
    <ul className="divide-y divide-rule">
      {groups.map((group) => {
        const open = expanded.has(group.merchantId)
        const panelId = `merchant-users-${group.merchantId}`
        return (
          <li key={group.merchantId} aria-label={group.name}>
            <div className="flex items-center gap-2 py-2 pr-4 pl-2">
              <button
                type="button"
                aria-expanded={open}
                aria-controls={panelId}
                aria-label={`${open ? 'Hide' : 'Show'} users of ${group.name}`}
                title={open ? 'Hide users' : 'Show users'}
                onClick={() => toggle(group.merchantId)}
                className="inline-flex size-8 shrink-0 items-center justify-center rounded-md text-muted hover:bg-accent hover:text-foreground"
              >
                {open ? <ChevronDown className="size-4" /> : <ChevronRight className="size-4" />}
              </button>
              <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-3 gap-y-1">
                <span className="truncate font-medium" title={group.name}>
                  {group.name}
                </span>
                <span className="text-xs tracking-wide text-muted">{group.code}</span>
                {group.status === 'inactive' && <Badge tone="neutral">Inactive</Badge>}
              </div>
              <span className="text-sm text-muted">
                {count(group.users, 'user', 'users')}
                {group.users > 0 && ` · ${group.active} active`}
              </span>
            </div>
            {open && (
              <div
                id={panelId}
                className="border-t border-rule bg-surface-sunken px-2 py-3 sm:px-4"
              >
                <MerchantUsers
                  group={group}
                  selected={selected}
                  onSelectedChange={onSelectedChange}
                  actions={actions}
                  currentUserId={currentUserId}
                  onOpenAll={onOpenAll}
                />
              </div>
            )}
          </li>
        )
      })}
    </ul>
  )
}

/** One merchant's users, a page at a time */
function MerchantUsers({
  group,
  selected,
  onSelectedChange,
  actions,
  currentUserId,
  onOpenAll,
}: Omit<MerchantUserGroupsProps, 'onOpenAll'> & {
  group: MerchantGroup
  onOpenAll: (merchantId: string) => void
}) {
  const [page, setPage] = useState(1)
  // A merchant with no users needs no request (the counts refresh with every user change)
  const { data, isPending, isError, refetch } = useQuery({
    ...usersQueryOptions({
      type: 'merchant',
      merchant: group.merchantId,
      page,
      pageSize: PAGE_SIZE,
    }),
    enabled: group.users > 0,
  })

  if (isError && !data) {
    return (
      <p className="flex items-center gap-3 px-1 py-2 text-sm text-danger">
        Couldn't load this merchant's users.
        <Button size="sm" variant="outline" onClick={() => void refetch()}>
          Try again
        </Button>
      </p>
    )
  }
  if (group.users === 0 || data?.total === 0) {
    return (
      <p className="flex items-center gap-2 px-1 py-2 text-sm text-muted">
        <Users className="size-4" aria-hidden />
        No users yet. Add one with New user.
      </p>
    )
  }

  return (
    <div className="flex flex-col gap-2">
      <div className="flex items-center justify-between gap-3 px-1">
        <p className="text-xs font-medium text-muted">{group.name}’s users</p>
        <Button
          size="sm"
          variant="ghost"
          aria-label={`Open all users of ${group.name}`}
          onClick={() => onOpenAll(group.merchantId)}
        >
          <ExternalLink /> Open all users
        </Button>
      </div>
      <div className="overflow-hidden rounded-md border border-border bg-surface">
        <UsersTable
          users={data?.items ?? []}
          loading={isPending}
          selected={selected}
          onSelectedChange={onSelectedChange}
          actions={actions}
          currentUserId={currentUserId}
          hideOrganisation
        />
        {data && data.total > PAGE_SIZE && (
          <div className="border-t border-border px-4 py-3">
            <Pagination
              page={page}
              pageSize={PAGE_SIZE}
              total={data.total}
              onPageChange={setPage}
            />
          </div>
        )}
      </div>
    </div>
  )
}
