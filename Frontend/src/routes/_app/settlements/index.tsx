import { useQuery, useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, Landmark, MapPin, SearchX, X } from 'lucide-react'
import { useCallback } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { Segmented } from '@/components/ui/segmented'
import { Select } from '@/components/ui/select'
import { EmptyState } from '@/components/ui/table'
import { sessionQueryOptions } from '@/features/auth/api'
import { PlaceFilter, useOrganisationOptions } from '@/features/organisations'
import { PERMISSIONS, requirePermission } from '@/features/permissions'
import {
  SETTLEMENT_STATUS_LABELS,
  SETTLEMENT_STATUSES,
  settlementSearchSchema,
  SettlementsTable,
  settlementsQueryOptions,
  type SettlementSearch,
} from '@/features/settlements'
import {
  DATE_RANGE_LABELS,
  DATE_RANGES,
  DEFAULT_DATE_RANGE,
  DEFAULT_PAGE_SIZE,
  PAGE_SIZES,
} from '@/features/transactions'
import { parseOption } from '@/lib/parse-option'

export const Route = createFileRoute('/_app/settlements/')({
  validateSearch: settlementSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context.queryClient, PERMISSIONS.TRANSACTIONS_READ),
  component: SettlementsPage,
})

const RANGE_OPTIONS = DATE_RANGES.map((r) => ({ value: r, label: DATE_RANGE_LABELS[r] }))
const COUNT = new Intl.NumberFormat('en-IN')

function SettlementsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const { merchants } = useOrganisationOptions()
  // A merchant user's own merchant is applied by the server; the filter is for Fintara staff
  const showMerchantFilter = user.userType === 'super-admin'
  const isBank = user.userType === 'bank'
  const { data, isPending, isError, refetch } = useQuery({
    ...settlementsQueryOptions(search),
    enabled: !isBank,
  })

  const range = search.range ?? DEFAULT_DATE_RANGE
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? DEFAULT_PAGE_SIZE
  const settlements = data?.items ?? []
  const total = data?.total ?? 0
  const filtered = Boolean(search.status || search.merchant || search.branch || search.outlet)

  const update = useCallback(
    (patch: Partial<SettlementSearch>) =>
      void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true }),
    [navigate],
  )
  const clearFilters = () =>
    void navigate({ search: (prev) => ({ range: prev.range, pageSize: prev.pageSize }) })

  const place = search.outlet ? 'Outlet' : search.branch ? 'Branch' : null
  const placeName = search.outlet
    ? settlements[0]?.outletName
    : search.branch
      ? settlements[0]?.branchName
      : null

  const empty = isBank ? (
    <EmptyState
      icon={<Landmark />}
      title="Settlements are shown for merchants"
      description="A settlement belongs to a merchant's terminal and carries no bank, so it can't be matched to a bank."
    />
  ) : filtered ? (
    <EmptyState
      icon={<SearchX />}
      title="No settlements match these filters"
      description="Try another status or a longer period."
      action={
        <Button variant="outline" onClick={clearFilters}>
          Clear filters
        </Button>
      }
    />
  ) : (
    <EmptyState
      icon={<Landmark />}
      title={`No settlements ${DATE_RANGE_LABELS[range].toLowerCase()}`}
      description="A settlement appears when a terminal closes its batch. Try a longer period if you expected some."
    />
  )

  return (
    <Page
      title="Settlements"
      figures={
        data
          ? [{ label: 'Settlements', value: COUNT.format(total), note: 'In this period' }]
          : undefined
      }
      bandAside={
        <>
          <div className="w-full sm:hidden">
            <Select
              aria-label="Period"
              value={range}
              onChange={(e) =>
                update({ range: parseOption(settlementSearchSchema.shape.range, e.target.value) })
              }
            >
              {RANGE_OPTIONS.map((o) => (
                <option key={o.value} value={o.value}>
                  {o.label}
                </option>
              ))}
            </Select>
          </div>
          <Segmented
            label="Period"
            options={RANGE_OPTIONS}
            value={range}
            onChange={(r) => update({ range: r })}
            className="hidden sm:inline-flex"
          />
        </>
      }
      toolbar={
        !isBank && (
          <>
            <Select
              aria-label="Status"
              value={search.status ?? ''}
              onChange={(e) =>
                update({ status: parseOption(settlementSearchSchema.shape.status, e.target.value) })
              }
              className="sm:w-44"
            >
              <option value="">All statuses</option>
              {SETTLEMENT_STATUSES.map((s) => (
                <option key={s} value={s}>
                  {SETTLEMENT_STATUS_LABELS[s]}
                </option>
              ))}
            </Select>
            {showMerchantFilter && (
              <Select
                aria-label="Merchant"
                value={search.merchant ?? ''}
                onChange={(e) =>
                  update({
                    merchant: e.target.value || undefined,
                    branch: undefined,
                    outlet: undefined,
                  })
                }
                className="sm:w-60"
              >
                <option value="">All merchants</option>
                {merchants.map((m) => (
                  <option key={m.id} value={m.id}>
                    {m.name}
                  </option>
                ))}
              </Select>
            )}
            <PlaceFilter
              value={{ branch: search.branch, outlet: search.outlet }}
              onChange={update}
              merchantId={showMerchantFilter ? search.merchant : undefined}
              enabled={!showMerchantFilter || Boolean(search.merchant)}
            />
          </>
        )
      }
      flush
    >
      {place && (
        <div className="flex items-center gap-2 border-b border-rule px-4 py-2 text-sm sm:px-6">
          <MapPin className="size-4 text-primary" aria-hidden />
          <span>
            {place}: <span className="font-medium">{placeName ?? 'selected'}</span>
          </span>
          <button
            type="button"
            onClick={() => update({ branch: undefined, outlet: undefined })}
            aria-label={`Show every ${place.toLowerCase()}`}
            className="ml-1 inline-flex size-6 items-center justify-center rounded text-muted hover:bg-accent hover:text-foreground"
          >
            <X className="size-3.5" />
          </button>
        </div>
      )}

      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load settlements"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : (
        <>
          <SettlementsTable
            settlements={settlements}
            loading={!isBank && isPending}
            firstNumber={(page - 1) * pageSize + 1}
            empty={empty}
          />
          {total > 0 && (
            <div className="border-t border-border px-4 py-3">
              <Pagination
                page={page}
                pageSize={pageSize}
                total={total}
                pageSizeOptions={PAGE_SIZES}
                onPageChange={(p) => update({ page: p })}
                onPageSizeChange={(size) => update({ pageSize: size })}
              />
            </div>
          )}
        </>
      )}
    </Page>
  )
}
