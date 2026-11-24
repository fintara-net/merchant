import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { CircleAlert, FileText, Plus, SearchX } from 'lucide-react'
import { useEffect, useState } from 'react'
import { z } from 'zod'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import { Pagination } from '@/components/ui/pagination'
import { SearchInput } from '@/components/ui/search-input'
import { Select } from '@/components/ui/select'
import { SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import {
  applicationsQueryOptions,
  LISTED_LOAN_STATUSES,
  LOAN_STATUS_LABELS,
  LoanStatusBadge,
  rs,
  type ApplicationListItem,
} from '@/features/loans'
import { formatMoney } from '@/features/transactions'
import { Can, PERMISSIONS, usePermissions } from '@/features/permissions'
import { cn } from '@/lib/utils'

const PAGE_SIZES = [10, 20, 50] as const

const searchSchema = z.object({
  q: z.string().optional().catch(undefined),
  status: z.enum(LISTED_LOAN_STATUSES).optional().catch(undefined),
  page: z.number().int().min(1).optional().catch(undefined),
  pageSize: z
    .number()
    .refine((n) => (PAGE_SIZES as readonly number[]).includes(n))
    .optional()
    .catch(undefined),
})

export const Route = createFileRoute('/_app/digital-lending/loans/applications/')({
  validateSearch: searchSchema,
  component: ApplicationsPage,
})

const formatDateTime = (value: string) =>
  new Date(value).toLocaleString('en-GB', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })

/** Every application, searchable by number, product, customer, mobile or bank (LOS report) */
function ApplicationsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const page = search.page ?? 1
  const pageSize = search.pageSize ?? 20
  const { data, isPending, isError, refetch } = useQuery(
    applicationsQueryOptions({ q: search.q, status: search.status, page, pageSize }),
  )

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

  const filtered = Boolean(search.q || search.status)
  const items = data?.items ?? []
  const total = data?.total ?? 0

  return (
    <Page
      title="Loan applications"
      figures={data ? [{ label: 'Applications', value: total.toLocaleString('en-IN') }] : undefined}
      bandAside={
        <Can permission={PERMISSIONS.LENDING_CREATE}>
          <Link
            to="/digital-lending/loans/apply"
            className={buttonVariants({ variant: 'inverse' })}
          >
            <Plus aria-hidden />
            New loan application
          </Link>
        </Can>
      }
      toolbar={
        <>
          <SearchInput
            value={text}
            onChange={setText}
            label="Search applications"
            placeholder="Number, product, customer, mobile or bank"
            className="sm:w-80"
          />
          <Select
            aria-label="Status"
            value={search.status ?? ''}
            onChange={(e) =>
              void navigate({
                search: (prev) => ({
                  ...prev,
                  status: (e.target.value || undefined) as
                    (typeof LISTED_LOAN_STATUSES)[number] | undefined,
                  page: undefined,
                }),
                replace: true,
              })
            }
            className="sm:w-44"
          >
            <option value="">All statuses</option>
            {LISTED_LOAN_STATUSES.map((s) => (
              <option key={s} value={s}>
                {LOAN_STATUS_LABELS[s]}
              </option>
            ))}
          </Select>
        </>
      }
      flush
    >
      <div className="border-b border-rule px-4 py-3 sm:px-5"></div>
      {isError ? (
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
            title="No applications match"
            description="Try another search or status."
            action={
              <Button
                variant="outline"
                onClick={() => {
                  setText('')
                  void navigate({ search: (prev) => ({ pageSize: prev.pageSize }) })
                }}
              >
                Clear filters
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon={<FileText />}
            title="No applications yet"
            description="Start one with “New loan application”."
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
                onPageSizeChange={(size) =>
                  void navigate({
                    search: (prev) => ({ ...prev, pageSize: size, page: undefined }),
                    replace: true,
                  })
                }
              />
            </div>
          )}
        </>
      )}
    </Page>
  )
}

function ApplicationsTable({ items, loading }: { items: ApplicationListItem[]; loading: boolean }) {
  const navigate = useNavigate()
  // Opening an application means working on it, which needs "Add"
  const canOpen = usePermissions().can(PERMISSIONS.LENDING_CREATE)
  const open = (id: string) =>
    canOpen &&
    void navigate({
      to: '/digital-lending/loans/applications/$applicationId',
      params: { applicationId: id },
    })

  return (
    <>
      {/* Tablet & desktop */}
      <div className="hidden md:block">
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th>Application no.</Th>
              <Th>Customer</Th>
              <Th>Product</Th>
              <Th>Bank</Th>
              <Th className="text-right">Loan (NPR)</Th>
              <Th>Plan</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows rows={8} columns={7} />
            ) : (
              items.map((a) => (
                <tr
                  key={a.id}
                  tabIndex={canOpen ? 0 : undefined}
                  onClick={() => open(a.id)}
                  onKeyDown={(e) => e.key === 'Enter' && open(a.id)}
                  className={cn(
                    canOpen &&
                      'cursor-pointer hover:bg-accent focus-visible:bg-accent focus-visible:outline-none',
                  )}
                >
                  <Td>
                    <span className="block font-semibold text-primary">{a.reference}</span>
                    <span className="block text-xs text-muted">{formatDateTime(a.createdAt)}</span>
                  </Td>
                  <Td>
                    {a.accountName}
                    <span className="block text-xs text-muted">{a.mobileMasked}</span>
                  </Td>
                  <Td className="max-w-56">
                    <span className="block truncate" title={a.productName}>
                      {a.productName}
                    </span>
                  </Td>
                  <Td>{a.bank.name}</Td>
                  <Td className="text-right font-semibold tabular-nums">
                    {formatMoney(a.loanPaisa)}
                  </Td>
                  <Td className="tabular-nums">
                    {a.tenure} × approx. {rs(a.emiPaisa)}
                  </Td>
                  <Td>
                    <LoanStatusBadge status={a.status} />
                    <span className="mt-0.5 block text-xs text-muted">{a.stageLabel}</span>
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
              onClick={() => open(a.id)}
              disabled={!canOpen}
              className="flex w-full items-start gap-3 px-4 py-3 text-left enabled:hover:bg-accent"
            >
              <span className="min-w-0 flex-1">
                <span className="block font-semibold text-primary">{a.reference}</span>
                <span className="block truncate text-sm">
                  {a.accountName}, {a.productName}
                </span>
                <span className="block text-xs text-muted">
                  {a.bank.name}, {formatDateTime(a.createdAt)}
                </span>
              </span>
              <span className="flex flex-col items-end gap-1">
                <span className="font-semibold tabular-nums">{rs(a.loanPaisa)}</span>
                <LoanStatusBadge status={a.status} />
              </span>
            </button>
          </li>
        ))}
      </ul>
    </>
  )
}
