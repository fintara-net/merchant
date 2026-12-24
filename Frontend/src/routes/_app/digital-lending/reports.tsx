import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert, FileText, Plus, SearchX, X } from 'lucide-react'
import { useEffect, useState, type ReactNode } from 'react'
import { z } from 'zod'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { SearchInput } from '@/components/ui/search-input'
import { Skeleton, SkeletonRows } from '@/components/ui/skeleton'
import { Input } from '@/components/ui/input'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import {
  applicationsQueryOptions,
  ApplicationDetailsSheet,
  BankBadge,
  catalogQueryOptions,
  downloadApplicationsExcel,
  ExcelExportButton,
  lendingBanksQueryOptions,
  LISTED_LOAN_STATUSES,
  LOAN_STATUS_LABELS,
  LoanStatusBadge,
  NoImeiBadge,
  PAYMENT_METHOD_LABELS,
  VccBadge,
  ProductThumb,
  SearchSelect,
  loanSummaryQueryOptions,
  rs,
  type ApplicationListItem,
  type LoanStats,
  type SettlementDue,
} from '@/features/loans'
import { Can, PERMISSIONS, usePermissions } from '@/features/permissions'
import { formatMoney, formatTransactionDate } from '@/features/transactions'
import { Filter } from '@/components/ui/filter'
import { PlaceFilter } from '@/features/organisations'
import { byName, cn } from '@/lib/utils'

const PAGE_SIZES = [10, 20, 50] as const

/** The EMI counts the banks offer, for the "Number of EMIs" filter */
const TENURES = [3, 6, 9, 12, 18] as const

/** A day as the date picker gives it */
const DAY = /^\d{4}-\d{2}-\d{2}$/

const searchSchema = z.object({
  q: z.string().optional().catch(undefined),
  status: z.enum(LISTED_LOAN_STATUSES).optional().catch(undefined),
  category: z.string().optional().catch(undefined),
  brand: z.string().optional().catch(undefined),
  productId: z.string().optional().catch(undefined),
  tenure: z.number().int().positive().optional().catch(undefined),
  bankId: z.string().optional().catch(undefined),
  /** Only loans sold without the IMEI */
  withoutImei: z.boolean().optional().catch(undefined),
  /** Only EMI loans, or only VCC sales */
  method: z.enum(['LOAN', 'VCC']).optional().catch(undefined),
  /** Started from / to these days (YYYY-MM-DD) */
  from: z.string().regex(DAY).optional().catch(undefined),
  to: z.string().regex(DAY).optional().catch(undefined),
  /** Only this branch's outlets, or this outlet (the server keeps it within what the user sees) */
  branchId: z.string().optional().catch(undefined),
  outletId: z.string().optional().catch(undefined),
  page: z.number().int().min(1).optional().catch(undefined),
  pageSize: z
    .number()
    .refine((n) => (PAGE_SIZES as readonly number[]).includes(n))
    .optional()
    .catch(undefined),
})
type ReportSearch = z.infer<typeof searchSchema>

export const Route = createFileRoute('/_app/digital-lending/reports')({
  validateSearch: searchSchema,
  component: ReportsPage,
})

const COUNT = new Intl.NumberFormat('en-IN')
const count = (n: number) => COUNT.format(n)

const formatDateTime = (value: string) =>
  new Date(value).toLocaleString('en-GB', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })

/** Digital Lending reports: today and the last 30 days, and every application */
function ReportsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  return (
    <Page
      title="Loan Applications Details"
      bandAside={
        <Can permission={PERMISSIONS.LENDING_CREATE}>
          <Link
            to="/digital-lending/loans/apply"
            className={buttonVariants({ variant: 'inverse' })}
          >
            <Plus aria-hidden />
            New BNPL EMI
          </Link>
        </Can>
      }
      panel={false}
    >
      {/* Branch and outlet: the summary and the list below both follow it */}
      <div className="mb-4 flex flex-wrap items-center gap-2 empty:hidden">
        <PlaceFilter
          value={{ branch: search.branchId, outlet: search.outletId }}
          onChange={({ branch, outlet }) =>
            void navigate({
              search: (prev) => ({ ...prev, branchId: branch, outletId: outlet, page: undefined }),
              replace: true,
            })
          }
        />
      </div>
      <Summary />
      <AllApplications />
    </Page>
  )
}

// --- Today and settlement due -------------------------------------------------------------------

function Summary() {
  const search = Route.useSearch()
  const { data, isLoadingError, refetch } = useQuery(
    loanSummaryQueryOptions({
      branchId: search.branchId,
      outletId: search.outletId,
      method: search.method,
    }),
  )

  // Only when there is nothing to show: a missed refresh keeps the last figures
  if (isLoadingError) {
    return (
      <section className="mb-4 rounded-lg border border-border bg-surface">
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load the summary"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      </section>
    )
  }

  return (
    <div className="mb-4 flex flex-col gap-4">
      <StatsPanel title="Today" stats={data?.today} />
      <SettlementDuePanel due={data?.settlementDue} />
    </div>
  )
}

interface Figure {
  label: string
  value: string | undefined
  highlight?: boolean
  wide?: boolean
}

function StatsPanel({ title, stats }: { title: string; stats: LoanStats | undefined }) {
  const items: Figure[] = [
    { label: 'Applications Started', value: stats && COUNT.format(stats.started) },
    { label: 'In Progress', value: stats && COUNT.format(stats.inProgress) },
    { label: 'Loans Approved', value: stats && COUNT.format(stats.booked), highlight: true },
    {
      label: 'Not Eligible / Cancelled',
      value: stats && `${COUNT.format(stats.rejected)} / ${COUNT.format(stats.cancelled)}`,
    },
    {
      label: 'EMI Sales',
      value: stats && rs(stats.bookedSalesPaisa),
      highlight: true,
      wide: true,
    },
  ]
  return <FiguresPanel title={title} items={items} columns="lg:grid-cols-5" />
}

/** Booked loans the bank hasn't settled to the store yet */
function SettlementDuePanel({ due }: { due: SettlementDue | undefined }) {
  const items: Figure[] = [
    { label: 'Loans Awaiting Settlement', value: due && COUNT.format(due.count) },
    { label: 'EMI Loan Amount', value: due && rs(due.loanPaisa) },
    {
      label: 'Oldest Booked',
      value: due && (due.oldestBookedAt ? formatTransactionDate(due.oldestBookedAt) : '–'),
    },
    {
      label: 'Settlement Amount Due',
      value: due && rs(due.settlementPaisa),
      highlight: true,
      wide: true,
    },
  ]
  return (
    <FiguresPanel
      title="Settlement Due"
      items={items}
      columns="lg:grid-cols-4"
      action={
        <Link
          to="/digital-lending/settlements"
          className={buttonVariants({ variant: 'outline', size: 'sm' })}
        >
          View settlements
        </Link>
      }
    />
  )
}

function FiguresPanel({
  title,
  items,
  columns,
  action,
}: {
  title: string
  items: Figure[]
  /** The columns on wide screens, e.g. "lg:grid-cols-5" */
  columns: string
  action?: ReactNode
}) {
  return (
    <section className="rounded-lg border border-border bg-surface px-4 pt-4 pb-4 sm:px-5">
      <div className="mb-3 flex items-center justify-between gap-3">
        <h2 className="text-base font-semibold">{title}</h2>
        {action}
      </div>
      <dl className={cn('grid grid-cols-2 gap-3 sm:grid-cols-3', columns)}>
        {items.map((item) => (
          <div
            key={item.label}
            className={cn(
              'rounded-md border px-3 py-2.5',
              item.highlight
                ? 'border-transparent bg-highlight text-highlight-ink'
                : 'border-border',
              item.wide && 'col-span-2 sm:col-span-1',
            )}
          >
            <dt className={cn('text-sm', item.highlight ? 'font-medium' : 'text-muted')}>
              {item.label}
            </dt>
            <dd className="mt-0.5 text-xl font-semibold tabular-nums">
              {item.value ?? <Skeleton className="mt-1 h-6 w-20" />}
            </dd>
          </div>
        ))}
      </dl>
    </section>
  )
}

// --- Every application ---------------------------------------------------------------------------

function AllApplications() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? PAGE_SIZES[0]
  const { data, isPending, isLoadingError, refetch } = useQuery(
    applicationsQueryOptions({
      q: search.q,
      status: search.status,
      category: search.category,
      brand: search.brand,
      productId: search.productId,
      tenure: search.tenure,
      bankId: search.bankId,
      withoutImei: search.withoutImei,
      method: search.method,
      from: search.from,
      to: search.to,
      branchId: search.branchId,
      outletId: search.outletId,
      page,
      pageSize,
    }),
  )
  // The filters' options: the catalog (sample) and the real bank list, each A–Z
  const { data: catalog } = useQuery(catalogQueryOptions)
  const { data: bankList } = useQuery(lendingBanksQueryOptions)
  const categories = [...(catalog?.categories ?? [])].sort((a, b) => byName(a.name, b.name))
  const brands = [...(catalog?.brands ?? [])].sort(byName)
  const products = [...(catalog?.products ?? [])]
    .filter(
      (p) =>
        (!search.category || p.categorySlug === search.category) &&
        (!search.brand || p.brand === search.brand),
    )
    .sort((a, b) => byName(a.name, b.name))
  const banks = [...(bankList ?? [])].sort((a, b) => byName(a.name, b.name))
  // How many there are with no search or filter, for "X of Y applications"
  const { data: everything } = useQuery(applicationsQueryOptions({ page: 1, pageSize: 1 }))

  // Today in Nepal Time, the latest day the date filter offers
  const [today] = useState(() =>
    new Date(Date.now() + (5 * 60 + 45) * 60_000).toISOString().slice(0, 10),
  )

  const update = (patch: Partial<ReportSearch>) =>
    void navigate({ search: (prev) => ({ ...prev, page: undefined, ...patch }), replace: true })

  // Typing searches after a short pause, without a Search button
  const [text, setText] = useState(search.q ?? '')
  useEffect(() => {
    const timer = window.setTimeout(() => {
      const q = text.trim() || undefined
      if (q !== search.q) {
        void navigate({ search: (prev) => ({ ...prev, q, page: undefined }), replace: true })
      }
    }, 300)
    return () => window.clearTimeout(timer)
  }, [text, search.q, navigate])

  const filtered = Boolean(
    search.q ||
    search.status ||
    search.category ||
    search.brand ||
    search.productId ||
    search.tenure ||
    search.bankId ||
    search.withoutImei ||
    search.method ||
    search.from ||
    search.to,
  )
  // The branch and outlet stay: they're chosen above, for the summary too
  const clearFilters = () => {
    setText('')
    void navigate({
      search: (prev) => ({
        pageSize: prev.pageSize,
        branchId: prev.branchId,
        outletId: prev.outletId,
      }),
      replace: true,
    })
  }
  const items = data?.items ?? []
  const total = data?.total ?? 0
  const all = everything?.total

  return (
    <section
      aria-labelledby="all-applications"
      className="overflow-hidden rounded-lg border border-border bg-surface"
    >
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border px-4 py-3 sm:px-5">
        <div>
          <h2 id="all-applications" className="text-base font-semibold">
            All Applications
          </h2>
          <p className="text-sm text-muted">
            {data && all !== undefined
              ? `${COUNT.format(total)} of ${COUNT.format(all)} ${all === 1 ? 'application' : 'applications'}`
              : 'Loading…'}
          </p>
        </div>
        <div className="flex w-full flex-wrap items-center gap-2 sm:w-auto">
          {filtered && (
            <Button variant="ghost" size="sm" onClick={clearFilters}>
              <X aria-hidden />
              Clear filters
            </Button>
          )}
          <ExcelExportButton
            empty={total === 0}
            onExport={() =>
              downloadApplicationsExcel({
                q: search.q,
                status: search.status,
                category: search.category,
                brand: search.brand,
                productId: search.productId,
                tenure: search.tenure,
                bankId: search.bankId,
                withoutImei: search.withoutImei,
                method: search.method,
                from: search.from,
                to: search.to,
                branchId: search.branchId,
                outletId: search.outletId,
              })
            }
          />
          <SearchInput
            value={text}
            onChange={setText}
            label="Search applications"
            placeholder="Number, customer or mobile"
            className="w-full sm:w-72"
          />
        </div>
      </div>

      <div className="grid gap-3 border-b border-rule px-4 py-3 sm:grid-cols-2 sm:px-5 lg:grid-cols-4">
        <Filter id="filter-from" label="From">
          <Input
            id="filter-from"
            type="date"
            value={search.from ?? ''}
            max={search.to ?? today}
            onChange={(e) => update({ from: e.target.value || undefined })}
          />
        </Filter>
        <Filter id="filter-to" label="To">
          <Input
            id="filter-to"
            type="date"
            value={search.to ?? ''}
            min={search.from}
            max={today}
            onChange={(e) => update({ to: e.target.value || undefined })}
          />
        </Filter>
        <Filter id="filter-status" label="Status">
          <SearchSelect
            id="filter-status"
            value={search.status ?? ''}
            onChange={(v) => update({ status: (v || undefined) as ReportSearch['status'] })}
            searchPlaceholder="Search statuses"
            options={[
              {
                value: '',
                label: 'All Statuses',
                aside: data ? count(data.counts.ALL) : undefined,
              },
              ...LISTED_LOAN_STATUSES.map((st) => ({
                value: st,
                label: LOAN_STATUS_LABELS[st],
                aside: data ? count(data.counts[st]) : undefined,
              })),
            ]}
          />
        </Filter>
        <Filter id="filter-category" label="Category">
          <SearchSelect
            id="filter-category"
            value={search.category ?? ''}
            onChange={(v) => update({ category: v || undefined, productId: undefined })}
            searchPlaceholder="Search categories"
            options={[
              { value: '', label: 'All Categories' },
              ...categories.map((c) => ({ value: c.slug, label: c.name })),
            ]}
          />
        </Filter>
        <Filter id="filter-brand" label="Brand">
          <SearchSelect
            id="filter-brand"
            value={search.brand ?? ''}
            onChange={(v) => update({ brand: v || undefined, productId: undefined })}
            searchPlaceholder="Search brands"
            options={[
              { value: '', label: 'All Brands' },
              ...brands.map((b) => ({ value: b, label: b })),
            ]}
          />
        </Filter>
        <Filter id="filter-product" label="Product">
          <SearchSelect
            id="filter-product"
            value={search.productId ?? ''}
            onChange={(v) => update({ productId: v || undefined })}
            searchPlaceholder="Search products, brands or models"
            emptyText="No products match."
            options={[
              { value: '', label: 'All Products' },
              ...products.map((p) => ({
                value: p.id,
                label: p.name,
                sub: `${p.categoryName} · ${p.brand}`,
                search: `${p.name} ${p.brand} ${p.sku} ${p.categoryName}`,
                thumb: (
                  <ProductThumb
                    categorySlug={p.categorySlug}
                    imageUrl={p.imageUrl}
                    className="size-7"
                  />
                ),
              })),
            ]}
          />
        </Filter>
        <Filter id="filter-tenure" label="Number of EMIs">
          <SearchSelect
            id="filter-tenure"
            value={search.tenure ? String(search.tenure) : ''}
            onChange={(v) => update({ tenure: v ? Number(v) : undefined })}
            searchPlaceholder="Search number of EMIs"
            options={[
              { value: '', label: 'All' },
              ...TENURES.map((t) => ({ value: String(t), label: String(t) })),
            ]}
          />
        </Filter>
        <Filter id="filter-bank" label="Bank">
          <SearchSelect
            id="filter-bank"
            value={search.bankId ?? ''}
            onChange={(v) => update({ bankId: v || undefined })}
            searchPlaceholder="Search banks"
            options={[
              { value: '', label: 'All Banks' },
              ...banks.map((b) => ({
                value: b.id,
                label: b.name,
                search: `${b.name} ${b.code}`,
                thumb: <BankBadge bank={b} className="h-6 w-12 border border-border px-1" />,
              })),
            ]}
          />
        </Filter>
        <Filter id="filter-mode" label="Mode">
          <SearchSelect
            id="filter-mode"
            value={search.method ?? ''}
            onChange={(v) => update({ method: v === 'LOAN' || v === 'VCC' ? v : undefined })}
            searchPlaceholder="Search modes"
            options={[
              { value: '', label: 'All' },
              { value: 'LOAN', label: PAYMENT_METHOD_LABELS.LOAN },
              { value: 'VCC', label: PAYMENT_METHOD_LABELS.VCC },
            ]}
          />
        </Filter>
        {/* IMEI filter, hidden for now (search param withoutImei still works)
        <Filter id="filter-imei" label="IMEI">
          <SearchSelect
            id="filter-imei"
            value={search.withoutImei ? 'without' : ''}
            onChange={(v) => update({ withoutImei: v === 'without' || undefined })}
            searchPlaceholder="Search"
            options={[
              { value: '', label: 'All' },
              { value: 'without', label: 'Sold without IMEI' },
            ]}
          />
        </Filter>
        */}
      </div>

      {isLoadingError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load applications"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : !isPending && items.length === 0 ? (
        filtered ? (
          <EmptyState
            icon={<SearchX />}
            title="No Applications Match"
            description="Try a different status, filter, number or name."
            action={
              <Button variant="outline" onClick={clearFilters}>
                Clear filters
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon={<FileText />}
            title="No Applications Yet"
            description="Loan applications you start appear here."
          />
        )
      ) : (
        <>
          <ApplicationsTable items={items} loading={isPending} />
          {total > 0 && (
            <div className="border-t border-border px-4 py-3">
              <Pagination
                page={page}
                pageSize={pageSize}
                total={total}
                pageSizeOptions={PAGE_SIZES}
                onPageChange={(p) =>
                  void navigate({ search: (prev) => ({ ...prev, page: p }), replace: true })
                }
                onPageSizeChange={(size) => update({ pageSize: size })}
              />
            </div>
          )}
        </>
      )}
    </section>
  )
}

/** A short list: the key columns and a View details button that opens the side panel */
function ApplicationsTable({ items, loading }: { items: ApplicationListItem[]; loading: boolean }) {
  // Opening an application means working on it, which needs "Add"
  const canOpen = usePermissions().can(PERMISSIONS.LENDING_CREATE)
  const [viewing, setViewing] = useState<ApplicationListItem | null>(null)

  return (
    <>
      {/* Tablet & desktop */}
      <div className="hidden md:block">
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th>Application No.</Th>
              <Th>Reference No.</Th>
              <Th>Customer</Th>
              <Th>Product</Th>
              <Th>Bank</Th>
              <Th className="text-right">EMI Loan Amount (NPR)</Th>
              <Th>Status</Th>
              <Th>
                <span className="sr-only">Details</span>
              </Th>
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows rows={8} columns={8} />
            ) : (
              items.map((a) => (
                <tr key={a.id} className="hover:bg-accent/60">
                  <Td>
                    <span className="block font-semibold text-primary">{a.reference}</span>
                    <span className="block text-xs text-muted">{formatDateTime(a.createdAt)}</span>
                  </Td>
                  <Td>
                    {/* The number for the stage reached; a draft has none yet */}
                    {a.ref.label === 'Application No.' ? (
                      <span className="text-muted">Not issued yet</span>
                    ) : (
                      <span className="font-medium">{a.ref.value}</span>
                    )}
                  </Td>
                  <Td className="max-w-44">
                    <span className="block truncate" title={a.accountName}>
                      {a.accountName}
                    </span>
                  </Td>
                  <Td className="max-w-56">
                    <span className="block truncate" title={a.productName}>
                      {a.productName}
                    </span>
                  </Td>
                  <Td>
                    <span className="inline-flex" title={a.bank.name}>
                      <BankBadge bank={a.bank} className="h-8 w-[72px] border border-border" />
                      <span className="sr-only">{a.bank.name}</span>
                    </span>
                  </Td>
                  <Td className="text-right font-semibold tabular-nums">
                    {formatMoney(a.loanPaisa)}
                  </Td>
                  <Td>
                    <span className="flex flex-wrap items-center gap-1.5">
                      <LoanStatusBadge status={a.status} />
                      {a.paymentMethod === 'VCC' && <VccBadge />}
                      {a.soldWithoutImei && <NoImeiBadge />}
                    </span>
                  </Td>
                  <Td className="text-right">
                    <Button variant="outline" size="sm" onClick={() => setViewing(a)}>
                      View details
                    </Button>
                  </Td>
                </tr>
              ))
            )}
          </TBody>
        </Table>
      </div>

      {/* Phone */}
      <ul className="divide-y divide-rule md:hidden">
        {items.map((a) => (
          <li key={a.id}>
            <button
              type="button"
              onClick={() => setViewing(a)}
              className="flex w-full items-start gap-3 px-4 py-3 text-left hover:bg-accent"
            >
              <span className="min-w-0 flex-1">
                <span className="block font-semibold text-primary">{a.reference}</span>
                <span className="block truncate text-sm">{a.accountName}</span>
                <span className="block truncate text-xs text-muted">{a.productName}</span>
              </span>
              <span className="flex flex-col items-end gap-1">
                <span className="font-semibold tabular-nums">{rs(a.loanPaisa)}</span>
                <LoanStatusBadge status={a.status} />
                {a.paymentMethod === 'VCC' && <VccBadge />}
                {a.soldWithoutImei && <NoImeiBadge />}
              </span>
            </button>
          </li>
        ))}
      </ul>

      <ApplicationDetailsSheet
        application={viewing}
        onClose={() => setViewing(null)}
        canOpen={canOpen}
      />
    </>
  )
}
