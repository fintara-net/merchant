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
import { PlaceFilter } from '@/features/organisations'
import { EmptyState } from '@/components/ui/table'
import {
  downloadSettlementsExcel,
  emiSalesQueryOptions,
  ExcelExportButton,
  LENDING_SETTLEMENT_RANGES,
  lendingBanksQueryOptions,
  LoanSettlementsTable,
  loanSettlementsQueryOptions,
  PAYMENT_METHOD_LABELS,
  rs,
  SETTLEMENT_STATE_LABELS,
  SETTLEMENT_STATES,
} from '@/features/loans'
import { PERMISSIONS, usePermissions } from '@/features/permissions'
import { DEFAULT_PAGE_SIZE, PAGE_SIZES } from '@/features/transactions'
import { parseOption } from '@/lib/parse-option'

const RANGES = LENDING_SETTLEMENT_RANGES.map((r) => r.value)
type LendingRange = (typeof RANGES)[number]

/** Few loans are approved in a day, so the page opens on the last 30 days */
const DEFAULT_RANGE: LendingRange = '30d'

/** "in the Last 7 Days", for the empty message */
const IN_RANGE: Record<LendingRange, string> = {
  today: 'Today',
  yesterday: 'Yesterday',
  '7d': 'in the Last 7 Days',
  '15d': 'in the Last 15 Days',
  '30d': 'in the Last 30 Days',
}

/** The EMI sales figure for each period */
const SALES_LABEL: Record<LendingRange, string> = {
  today: 'EMI Sales Today',
  yesterday: 'EMI Sales Yesterday',
  '7d': 'EMI Sales, Last 7 Days',
  '15d': 'EMI Sales, Last 15 Days',
  '30d': 'EMI Sales, Last 30 Days',
}

const searchSchema = z.object({
  range: z.enum(RANGES).optional().catch(undefined),
  /** A bank's LOS code */
  bank: z.string().optional().catch(undefined),
  state: z.enum(SETTLEMENT_STATES).optional().catch(undefined),
  /** Only EMI loans, or only VCC sales */
  method: z.enum(['LOAN', 'VCC']).optional().catch(undefined),
  /** Only this branch's outlets, or this outlet (the server keeps it within what the user sees) */
  branchId: z.string().optional().catch(undefined),
  outletId: z.string().optional().catch(undefined),
  page: z.number().int().positive().optional().catch(undefined),
  pageSize: z.number().int().positive().max(100).optional().catch(undefined),
})

export const Route = createFileRoute('/_app/digital-lending/settlements/')({
  validateSearch: searchSchema,
  component: LoanSettlementsPage,
})

const RANGE_OPTIONS = LENDING_SETTLEMENT_RANGES.map((r) => ({ value: r.value, label: r.label }))
const COUNT = new Intl.NumberFormat('en-IN')

/** Approved loans: what each bank pays out to the store, and EMI sales by period (as in the demo) */
function LoanSettlementsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const range = search.range ?? DEFAULT_RANGE
  const filters = {
    bank: search.bank,
    state: search.state,
    method: search.method,
    branchId: search.branchId,
    outletId: search.outletId,
  }
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? DEFAULT_PAGE_SIZE
  const { data, isPending, isLoadingError, refetch } = useQuery(
    loanSettlementsQueryOptions({ range, ...filters, page, pageSize }),
  )
  const { data: sales } = useQuery(
    emiSalesQueryOptions({
      branchId: search.branchId,
      outletId: search.outletId,
      method: search.method,
    }),
  )
  // The bank filter lists the real banks, A–Z
  const { data: bankList } = useQuery(lendingBanksQueryOptions)
  const banks = [...(bankList ?? [])].sort((a, b) => a.name.localeCompare(b.name))
  const canSettle = usePermissions().can(PERMISSIONS.LENDING_CREATE)

  const settlements = data?.items ?? []
  const total = data?.total ?? 0

  const update = useCallback(
    (patch: Partial<z.infer<typeof searchSchema>>) =>
      void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true }),
    [navigate],
  )
  const clearFilters = () =>
    void navigate({ search: (prev) => ({ range: prev.range, pageSize: prev.pageSize }) })

  const empty =
    search.bank || search.state || search.method || search.branchId || search.outletId ? (
      <EmptyState
        icon={<SearchX />}
        title={`No Approved Loans ${IN_RANGE[range]}`}
        description="Try another status, mode, bank or place."
        action={
          <Button variant="outline" onClick={clearFilters}>
            Clear filters
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<Landmark />}
        title={`No Approved Loans ${IN_RANGE[range]}`}
        description="Loans appear here once the bank books them. Try a longer period if you expected some."
      />
    )

  return (
    <Page
      title="Settlements"
      sixFigures
      figures={[
        {
          label: 'Settlements',
          value: data ? COUNT.format(total) : '–',
          note: 'Approved loans in this period',
        },
        ...RANGES.map((r) => {
          const s = sales?.find((x) => x.range === r)
          return {
            label: SALES_LABEL[r],
            value: s ? rs(s.salesPaisa) : '–',
            note: s ? `${s.count} ${s.count === 1 ? 'sale' : 'sales'}` : '',
          }
        }),
      ]}
      bandAside={
        <>
          <div className="w-full sm:hidden">
            <Select
              aria-label="Period"
              value={range}
              onChange={(e) =>
                update({ range: parseOption(searchSchema.shape.range, e.target.value) })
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
        <>
          <Select
            aria-label="Status"
            value={search.state ?? ''}
            onChange={(e) =>
              update({ state: parseOption(searchSchema.shape.state, e.target.value) })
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
            aria-label="Mode"
            value={search.method ?? ''}
            onChange={(e) =>
              update({ method: parseOption(searchSchema.shape.method, e.target.value) })
            }
            className="sm:w-40"
          >
            <option value="">All modes</option>
            <option value="LOAN">{PAYMENT_METHOD_LABELS.LOAN}</option>
            <option value="VCC">{PAYMENT_METHOD_LABELS.VCC}</option>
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
          <PlaceFilter
            value={{ branch: search.branchId, outlet: search.outletId }}
            onChange={({ branch, outlet }) => update({ branchId: branch, outletId: outlet })}
          />
        </>
      }
      actions={
        <ExcelExportButton
          empty={total === 0}
          onExport={() => downloadSettlementsExcel({ range, ...filters })}
        />
      }
      flush
    >
      {isLoadingError ? (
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
