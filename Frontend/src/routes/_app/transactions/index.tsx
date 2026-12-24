import { useQuery, useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, FileSpreadsheet, MapPin, ReceiptText, SearchX, X } from 'lucide-react'
import { useCallback, useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { Segmented } from '@/components/ui/segmented'
import { Select } from '@/components/ui/select'
import { EmptyState } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import { sessionQueryOptions } from '@/features/auth/api'
import { Can, PERMISSIONS, requirePermission } from '@/features/permissions'
import { formErrorsFrom } from '@/lib/form-errors'
import { saveFile } from '@/lib/save-file'
import {
  applyScope,
  DATE_RANGE_LABELS,
  DATE_RANGES,
  DEFAULT_DATE_RANGE,
  DEFAULT_PAGE_SIZE,
  exportTransactions,
  OnlinePaymentsNotice,
  PAGE_SIZES,
  transactionSearchSchema,
  TransactionDetails,
  TransactionFilters,
  TransactionReceipt,
  TransactionSearchBar,
  TransactionsTable,
  transactionScope,
  transactionsQueryOptions,
  type DateRange,
  type Transaction,
  type TransactionSearch,
} from '@/features/transactions'
import { parseOption } from '@/lib/parse-option'

export const Route = createFileRoute('/_app/transactions/')({
  validateSearch: transactionSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context.queryClient, PERMISSIONS.TRANSACTIONS_READ),
  component: TransactionsPage,
})

const RANGE_OPTIONS = DATE_RANGES.map((r) => ({ value: r, label: DATE_RANGE_LABELS[r] }))
const COUNT = new Intl.NumberFormat('en-IN')

/** "No transactions …" reads naturally for every period */
const PERIOD_PHRASE: Record<DateRange, string> = {
  today: 'today',
  yesterday: 'yesterday',
  '7d': 'in the last 7 days',
  '30d': 'in the last 30 days',
  month: 'this month',
}

function TransactionsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const scope = transactionScope(user)
  // The backend applies the same bank/merchant restriction from the signed-in user
  const filters = applyScope(search, scope)
  // isLoadingError: only when there's nothing to show. A refresh that fails keeps the list on screen
  const { data, isPending, isLoadingError, isRefetchError, refetch } = useQuery(
    transactionsQueryOptions(filters),
  )
  const [open, setOpen] = useState<Transaction | null>(null)
  const [exporting, setExporting] = useState(false)
  const [receipt, setReceipt] = useState<Transaction | null>(null)
  // The receipt replaces the details panel, so only one dialog is ever open
  const showReceipt = (transaction: Transaction) => {
    setOpen(null)
    setReceipt(transaction)
  }

  const range = search.range ?? DEFAULT_DATE_RANGE
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? DEFAULT_PAGE_SIZE
  const transactions = data?.items ?? []
  const total = data?.total ?? 0
  const showOnline = data !== undefined && data.onlinePayments !== 'off'
  const onlineUnavailable = data?.onlinePayments === 'unavailable'
  // An open payment follows the refreshed list, e.g. from pending to successful
  const latest = (t: Transaction | null) => t && (transactions.find((x) => x.id === t.id) ?? t)
  // Filters the user chose in the toolbar (the period is always set)
  const filtered = Boolean(
    search.status ||
    search.mode ||
    search.branch ||
    search.outlet ||
    search.q ||
    (scope.showBankFilter && search.bank) ||
    (scope.showMerchantFilter && search.merchant),
  )

  // Any filter change goes back to page 1, unless the change *is* the page
  const update = useCallback(
    (patch: Partial<TransactionSearch>) =>
      void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true }),
    [navigate],
  )
  const clearFilters = () =>
    void navigate({ search: (prev) => ({ range: prev.range, pageSize: prev.pageSize }) })

  // Everything matching the filters, not just this page; the server refuses very large exports
  const downloadExport = async () => {
    setExporting(true)
    try {
      const file = await exportTransactions(filters)
      saveFile(file.blob, file.fileName ?? 'transactions.xlsx')
      toast.success('Export downloaded')
    } catch (error) {
      toast.error(formErrorsFrom(error).root ?? "The export couldn't be made. Try again.")
    } finally {
      setExporting(false)
    }
  }

  // Opened from a branch page: name the branch or outlet the list is limited to
  const place = search.outlet
    ? { label: 'Outlet', name: transactions.find((t) => t.outletId === search.outlet)?.outletName }
    : search.branch
      ? {
          label: 'Branch',
          name: transactions.find((t) => t.branchId === search.branch)?.branchName,
        }
      : null

  const empty =
    total > 0 ? (
      // The list got shorter, e.g. online payments became unavailable, and this page is past its end
      <EmptyState
        icon={<SearchX />}
        title="There's nothing on this page any more"
        description="The list is shorter than it was."
        action={
          <Button variant="outline" onClick={() => update({ page: undefined })}>
            Go to the first page
          </Button>
        }
      />
    ) : onlineUnavailable ? (
      <EmptyState
        icon={<CircleAlert />}
        title={
          search.mode === 'online'
            ? 'Online payments are unavailable right now'
            : `No card or QR transactions ${filtered ? 'match these filters' : PERIOD_PHRASE[range]}`
        }
        description="There may be online payments that can't be shown yet."
        action={
          <Button variant="outline" onClick={() => void refetch()}>
            Try again
          </Button>
        }
      />
    ) : filtered ? (
      <EmptyState
        icon={<SearchX />}
        title="No transactions match these filters"
        description={`Nothing ${PERIOD_PHRASE[range]} matches. Try another filter or a longer period.`}
        action={
          <Button variant="outline" onClick={clearFilters}>
            Clear filters
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<ReceiptText />}
        title={`No transactions ${PERIOD_PHRASE[range]}`}
        description={`${showOnline ? 'Card, QR and online' : 'Card and QR'} payments appear here as they are processed. Try a longer period if you expected some.`}
      />
    )

  return (
    <Page
      title="Transactions"
      figures={
        data
          ? [
              {
                label: 'Transactions',
                value: COUNT.format(total),
                note: onlineUnavailable ? 'Without online payments' : 'In this period',
              },
            ]
          : undefined
      }
      bandAside={
        <>
          {/* Phone: a dropdown; the button strip doesn't fit */}
          <div className="w-full sm:hidden">
            <Select
              aria-label="Period"
              value={range}
              onChange={(e) =>
                update({ range: parseOption(transactionSearchSchema.shape.range, e.target.value) })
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
      toolbar={<TransactionSearchBar value={filters} onChange={update} showOnline={showOnline} />}
      actions={
        <Can permission={PERMISSIONS.TRANSACTIONS_EXPORT}>
          <Button
            variant="outline"
            loading={exporting}
            disabled={total === 0}
            title={total === 0 ? 'Nothing to export for these filters' : 'Download as Excel'}
            onClick={() => void downloadExport()}
            className="hidden sm:inline-flex"
          >
            <FileSpreadsheet /> Export
          </Button>
        </Can>
      }
      flush
    >
      {place && (
        <div className="flex items-center gap-2 border-b border-rule px-4 py-2 text-sm sm:px-6">
          <MapPin className="size-4 text-primary" aria-hidden />
          <span>
            {place.label}: <span className="font-medium">{place.name ?? 'selected'}</span>
          </span>
          <button
            type="button"
            onClick={() => update({ branch: undefined, outlet: undefined })}
            aria-label={`Show every ${place.label.toLowerCase()}`}
            className="ml-1 inline-flex size-6 items-center justify-center rounded text-muted hover:bg-accent hover:text-foreground"
          >
            <X className="size-3.5" />
          </button>
        </div>
      )}
      <TransactionFilters
        value={filters}
        onChange={update}
        showBankFilter={scope.showBankFilter}
        showMerchantFilter={scope.showMerchantFilter}
        showPlaceFilter={scope.showPlaceFilter}
        showOnline={showOnline}
      />
      {onlineUnavailable && <OnlinePaymentsNotice />}
      {isRefetchError && (
        <p role="status" className="border-b border-rule px-4 py-2 text-sm text-muted">
          The list couldn't be refreshed, so it may be out of date. Trying again by itself.
        </p>
      )}
      {isLoadingError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load transactions"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : (
        <>
          <TransactionsTable
            transactions={transactions}
            loading={isPending}
            onOpen={setOpen}
            onReceipt={showReceipt}
            firstNumber={(page - 1) * pageSize + 1}
            hideBankColumn={!scope.showBankColumn}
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

      <TransactionDetails
        transaction={latest(open)}
        onClose={() => setOpen(null)}
        onReceipt={showReceipt}
        showBank={scope.showBankColumn}
      />
      <TransactionReceipt
        transaction={latest(receipt)}
        onClose={() => setReceipt(null)}
        showBank={scope.showBankColumn}
      />
    </Page>
  )
}
