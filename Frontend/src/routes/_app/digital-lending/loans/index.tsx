import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert, FileText, Plus } from 'lucide-react'
import type { ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import {
  LoanStatusBadge,
  loanSummaryQueryOptions,
  rs,
  type ApplicationListItem,
  type LoanStats,
} from '@/features/loans'
import { formatMoney } from '@/features/transactions'
import { cn } from '@/lib/utils'
import { Can, PERMISSIONS, usePermissions } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/loans/')({
  component: LoansPage,
})

const COUNT = new Intl.NumberFormat('en-IN')

const formatDateTime = (value: string) =>
  new Date(value).toLocaleString('en-GB', {
    day: 'numeric',
    month: 'short',
    hour: '2-digit',
    minute: '2-digit',
  })

/** The LOS store dashboard: today, the last 30 days, and the latest applications */
function LoansPage() {
  const { data, isPending, isError, refetch } = useQuery(loanSummaryQueryOptions)

  return (
    <Page
      title="Loans"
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
      panel={false}
    >
      {isError ? (
        <Panel title="Loans">
          <EmptyState
            icon={<CircleAlert />}
            title="Couldn't load loans"
            description="Check your connection, then try again."
            action={
              <Button variant="outline" onClick={() => void refetch()}>
                Try again
              </Button>
            }
          />
        </Panel>
      ) : isPending ? (
        <div className="flex flex-col gap-4">
          <Skeleton className="h-36 w-full" />
          <Skeleton className="h-36 w-full" />
          <Skeleton className="h-64 w-full" />
        </div>
      ) : (
        <>
          <StatsPanel title="Today" stats={data.today} />
          <StatsPanel title="Last 30 days" stats={data.last30Days} />
          <Panel
            title="Latest applications"
            aside={
              <Link
                to="/digital-lending/loans/applications"
                className="text-sm font-medium text-primary underline-offset-4 hover:underline"
              >
                See all applications
              </Link>
            }
            flush
          >
            <LatestApplications applications={data.recent} />
          </Panel>
        </>
      )}
    </Page>
  )
}

function StatsPanel({ title, stats }: { title: string; stats: LoanStats }) {
  return (
    <Panel title={title}>
      <dl className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5">
        <Stat label="Applications started" value={COUNT.format(stats.started)} />
        <Stat label="In progress" value={COUNT.format(stats.inProgress)} />
        <Stat label="Loans booked" value={COUNT.format(stats.booked)} highlight />
        <Stat
          label="Not eligible / cancelled"
          value={`${COUNT.format(stats.rejected)} / ${COUNT.format(stats.cancelled)}`}
        />
        <Stat
          label="Sales on 0% EMI"
          value={rs(stats.bookedSalesPaisa)}
          highlight
          className="col-span-2 sm:col-span-1"
        />
      </dl>
    </Panel>
  )
}

function Stat({
  label,
  value,
  highlight = false,
  className,
}: {
  label: string
  value: string
  highlight?: boolean
  className?: string
}) {
  return (
    <div
      className={cn(
        'rounded-md border px-3 py-2.5',
        highlight ? 'border-transparent bg-brand-gradient text-white' : 'border-border',
        className,
      )}
    >
      <dt className={cn('text-xs', highlight ? 'text-white' : 'text-muted')}>{label}</dt>
      <dd className="mt-0.5 text-xl font-semibold tabular-nums">{value}</dd>
    </div>
  )
}

function LatestApplications({ applications }: { applications: ApplicationListItem[] }) {
  if (applications.length === 0) {
    return (
      <EmptyState
        icon={<FileText />}
        title="No applications yet"
        description="Start one with “New loan application”."
      />
    )
  }

  return (
    <>
      {/* Tablet & desktop */}
      <div className="hidden md:block">
        <Table>
          <THead>
            <tr>
              <Th>Loan eligibility no.</Th>
              <Th>Customer</Th>
              <Th>Product</Th>
              <Th className="text-right">Loan (NPR)</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {applications.map((a) => (
              <tr key={a.id}>
                <Td className="whitespace-nowrap">
                  <ApplicationLink id={a.id}>{a.reference}</ApplicationLink>
                  <span className="block text-xs text-muted">{formatDateTime(a.createdAt)}</span>
                </Td>
                <Td>{a.accountName}</Td>
                <Td className="max-w-64">
                  <span className="block truncate" title={a.productName}>
                    {a.productName}
                  </span>
                  <span className="block truncate text-xs text-muted">
                    {a.bank.name}, {a.tenure} months
                  </span>
                </Td>
                <Td className="text-right font-semibold tabular-nums">
                  {formatMoney(a.loanPaisa)}
                </Td>
                <Td>
                  <LoanStatusBadge status={a.status} />
                </Td>
              </tr>
            ))}
          </TBody>
        </Table>
      </div>

      {/* Phone */}
      <ul className="divide-y divide-rule md:hidden">
        {applications.map((a) => (
          <li key={a.id} className="flex items-start gap-3 px-4 py-3">
            <span className="min-w-0 flex-1">
              <ApplicationLink id={a.id}>{a.reference}</ApplicationLink>
              <span className="block truncate text-sm">
                {a.accountName}, {a.productName}
              </span>
              <span className="block text-xs text-muted">{formatDateTime(a.createdAt)}</span>
            </span>
            <span className="flex flex-col items-end gap-1">
              <span className="font-semibold tabular-nums">{rs(a.loanPaisa)}</span>
              <LoanStatusBadge status={a.status} />
            </span>
          </li>
        ))}
      </ul>
    </>
  )
}

function ApplicationLink({ id, children }: { id: string; children: ReactNode }) {
  // Opening an application means working on it, which needs "Add"
  const { can } = usePermissions()
  if (!can(PERMISSIONS.LENDING_CREATE))
    return <span className="block font-semibold">{children}</span>
  return (
    <Link
      to="/digital-lending/loans/applications/$applicationId"
      params={{ applicationId: id }}
      className="block font-semibold text-primary underline-offset-4 hover:underline"
    >
      {children}
    </Link>
  )
}

function Panel({
  title,
  aside,
  flush = false,
  children,
}: {
  title: string
  aside?: ReactNode
  flush?: boolean
  children: ReactNode
}) {
  return (
    <section className="overflow-hidden rounded-lg border border-border bg-surface">
      <div
        className={cn(
          'flex items-center justify-between gap-3',
          flush ? 'border-b border-border px-4 py-3' : 'px-4 pt-4 pb-3 sm:px-5',
        )}
      >
        <h2 className="text-sm font-semibold">{title}</h2>
        {aside}
      </div>
      <div className={cn(!flush && 'px-4 pb-4 sm:px-5')}>{children}</div>
    </section>
  )
}
