import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, Landmark, SearchX } from 'lucide-react'
import { useCallback } from 'react'
import { z } from 'zod'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { Segmented } from '@/components/ui/segmented'
import { Select } from '@/components/ui/select'
import { EmptyState } from '@/components/ui/table'
import {
  catalogQueryOptions,
  LoanSettlementsTable,
  loanSettlementsQueryOptions,
  rs,
  SETTLEMENT_STATE_LABELS,
  SETTLEMENT_STATES,
  type LoanSettlementSearch,
  type SettlementState,
} from '@/features/loans'
import { PERMISSIONS, usePermissions } from '@/features/permissions'
import {
  DATE_RANGE_LABELS,
  DATE_RANGES,
  DEFAULT_PAGE_SIZE,
  PAGE_SIZES,
  type DateRange,
} from '@/features/transactions'

/** Few loans are approved in a day, so the page opens on the last 30 days */
const DEFAULT_RANGE: DateRange = '30d'

const searchSchema = z.object({
  range: z.enum(DATE_RANGES).optional().catch(undefined),
  /** A bank's LOS code */
  bank: z.string().optional().catch(undefined),
  state: z.enum(SETTLEMENT_STATES).optional().catch(undefined),
  page: z.number().int().positive().optional().catch(undefined),
  pageSize: z.number().int().positive().max(100).optional().catch(undefined),
})

export const Route = createFileRoute('/_app/digital-lending/settlements/')({
  validateSearch: searchSchema,
  component: LoanSettlementsPage,
})

const RANGE_OPTIONS = DATE_RANGES.map((r) => ({ value: r, label: DATE_RANGE_LABELS[r] }))
const COUNT = new Intl.NumberFormat('en-IN')

/** Approved loan applications: what each bank pays out to the store (layout as Payments > Settlements) */
function LoanSettlementsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const range = search.range ?? DEFAULT_RANGE
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? DEFAULT_PAGE_SIZE
  const { data, isPending, isError, refetch } = useQuery(
    loanSettlementsQueryOptions({ range, bank: search.bank, state: search.state, page, pageSize }),
  )
  const { data: catalog } = useQuery(catalogQueryOptions)
  const banks = catalog?.banks ?? []
  const canSettle = usePermissions().can(PERMISSIONS.LENDING_CREATE)

  const settlements = data?.items ?? []
  const total = data?.total ?? 0

  const update = useCallback(
    (patch: Partial<LoanSettlementSearch>) =>
      void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true }),
    [navigate],
  )
  const clearFilters = () =>
    void navigate({ search: (prev) => ({ range: prev.range, pageSize: prev.pageSize }) })

  const empty =
    search.bank || search.state ? (
      <EmptyState
        icon={<SearchX />}
        title="No settlements match these filters"
        description="Try another status, bank or a longer period."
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
        description="A settlement appears when a loan application is approved. Try a longer period if you expected some."
      />
    )

  return (
    <Page
      title="Settlements"
      figures={
        data
          ? [
              { label: 'Settlements', value: COUNT.format(total), note: 'Approved loans' },
              {
                label: 'Loan amount',
                value: rs(data.totalLoanPaisa),
                note: 'Paid by the banks',
              },
            ]
          : undefined
      }
      bandAside={
        <>
          <div className="w-full sm:hidden">
            <Select
              aria-label="Period"
              value={range}
              onChange={(e) => update({ range: e.target.value as DateRange })}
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
        <>
          <Select
            aria-label="Status"
            value={search.state ?? ''}
            onChange={(e) =>
              update({ state: (e.target.value || undefined) as SettlementState | undefined })
            }
            className="sm:w-44"
          >
            <option value="">All statuses</option>
            {SETTLEMENT_STATES.map((st) => (
              <option key={st} value={st}>
                {SETTLEMENT_STATE_LABELS[st]}
              </option>
            ))}
          </Select>
          <Select
            aria-label="Bank"
            value={search.bank ?? ''}
            onChange={(e) => update({ bank: e.target.value || undefined })}
            className="sm:w-64"
          >
            <option value="">All banks</option>
            {banks.map((b) => (
              <option key={b.code} value={b.code}>
                {b.name}
              </option>
            ))}
          </Select>
        </>
      }
      flush
    >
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
          <LoanSettlementsTable
            settlements={settlements}
            loading={isPending}
            firstNumber={(page - 1) * pageSize + 1}
            canSettle={canSettle}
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
