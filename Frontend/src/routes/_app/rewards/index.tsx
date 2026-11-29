import { useQuery, useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, Gift } from 'lucide-react'
import { useCallback, useDeferredValue, useEffect, useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { SearchInput } from '@/components/ui/search-input'
import { Select } from '@/components/ui/select'
import { EmptyState } from '@/components/ui/table'
import { sessionQueryOptions } from '@/features/auth/api'
import { issuingBanksQueryOptions } from '@/features/issuing-banks'
import { Can, PERMISSIONS } from '@/features/permissions'
import {
  IssuanceDetails,
  IssuancesTable,
  REWARD_PAGE_SIZES,
  REWARD_STATUS_LABELS,
  REWARD_STATUSES,
  rewardIssuancesQueryOptions,
  rewardSearchSchema,
  type RewardIssuance,
  type RewardSearch,
} from '@/features/rewards'

export const Route = createFileRoute('/_app/rewards/')({
  validateSearch: rewardSearchSchema,
  component: RewardHistoryPage,
})

const COUNT = new Intl.NumberFormat('en-IN')
const DEFAULT_PAGE_SIZE = REWARD_PAGE_SIZES[0]

function RewardHistoryPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const isSuperAdmin = user.userType === 'super-admin'
  // Bank users always get their own bank's rewards: the server ignores any bank filter from them
  const filters: RewardSearch = isSuperAdmin ? search : { ...search, bank: undefined }
  const { data, isPending, isError, refetch } = useQuery(
    rewardIssuancesQueryOptions({ ...filters, pageSize: filters.pageSize ?? DEFAULT_PAGE_SIZE }),
  )
  const banks = useQuery({ ...issuingBanksQueryOptions, enabled: isSuperAdmin })
  const [open, setOpen] = useState<RewardIssuance | null>(null)
  const [query, setQuery] = useState(search.q ?? '')
  const deferredQuery = useDeferredValue(query)

  const update = useCallback(
    (patch: Partial<RewardSearch>) =>
      void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true }),
    [navigate],
  )

  // Search as the user types, without a request per keystroke
  useEffect(() => {
    const q = deferredQuery.trim() || undefined
    if (q !== search.q) update({ q })
  }, [deferredQuery, search.q, update])

  const filtered = Boolean(search.status || search.q || (isSuperAdmin && search.bank))
  const clearFilters = () => {
    setQuery('')
    void navigate({ search: (prev) => ({ pageSize: prev.pageSize }) })
  }

  return (
    <Page
      title="Reward history"
      figures={
        data
          ? [
              {
                label: 'Rewards',
                value: COUNT.format(data.total),
                note: filtered ? 'Matching the filters' : 'All time',
              },
            ]
          : undefined
      }
      actions={
        user.userType === 'bank' && (
          <Can permission={PERMISSIONS.REWARDS_CREATE}>
            <Button onClick={() => void navigate({ to: '/rewards/issue' })}>
              <Gift /> Issue reward
            </Button>
          </Can>
        )
      }
      toolbar={
        <>
          <SearchInput
            label="Search rewards"
            placeholder="Reward, reference, last digits or issuance ID"
            value={query}
            onChange={setQuery}
          />
          <Select
            aria-label="Status"
            value={search.status ?? ''}
            onChange={(e) =>
              update({ status: (e.target.value || undefined) as RewardSearch['status'] })
            }
          >
            <option value="">All statuses</option>
            {REWARD_STATUSES.map((s) => (
              <option key={s} value={s}>
                {REWARD_STATUS_LABELS[s]}
              </option>
            ))}
          </Select>
          {isSuperAdmin && (
            <Select
              aria-label="Bank"
              value={search.bank ?? ''}
              onChange={(e) => update({ bank: e.target.value || undefined })}
            >
              <option value="">All banks</option>
              {(banks.data ?? []).map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </Select>
          )}
        </>
      }
      flush
    >
      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Rewards couldn't be loaded"
          description="Check your connection and try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : isPending ? (
        <p className="p-6 text-sm text-muted">Loading rewards…</p>
      ) : (
        <>
          <IssuancesTable
            issuances={data.items}
            showBank={isSuperAdmin}
            onOpen={setOpen}
            onClearFilters={filtered ? clearFilters : undefined}
          />
          {data.total > 0 && (
            <div className="border-t border-rule px-4 py-3">
              <Pagination
                page={data.page}
                pageSize={data.pageSize}
                total={data.total}
                pageSizeOptions={REWARD_PAGE_SIZES}
                onPageChange={(page) =>
                  void navigate({ search: (prev) => ({ ...prev, page }), replace: true })
                }
                onPageSizeChange={(pageSize) => update({ pageSize })}
              />
            </div>
          )}
        </>
      )}

      <IssuanceDetails issuance={open} onClose={() => setOpen(null)} showBank={isSuperAdmin} />
    </Page>
  )
}
