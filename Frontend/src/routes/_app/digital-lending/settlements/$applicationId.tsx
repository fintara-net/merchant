import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { CircleAlert, CircleCheck, FileText } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import {
  applicationQueryOptions,
  approxRs,
  BankBadge,
  loansApi,
  Notice,
  Receipt,
  rs,
  useLoanAction,
  VatBillField,
  type Application,
} from '@/features/loans'
import { PERMISSIONS, requirePermission } from '@/features/permissions'
import { formatTransactionDate } from '@/features/transactions'

export const Route = createFileRoute('/_app/digital-lending/settlements/$applicationId')({
  // Settling a loan needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: SettlePage,
})

const BACK = '/digital-lending/settlements'

/** Settle a booked loan: the loan's key details, and the store uploads its VAT bill */
function SettlePage() {
  const { applicationId } = Route.useParams()
  const { data: app, error, isPending } = useQuery(applicationQueryOptions(applicationId))

  if (isPending) {
    return (
      <Page title="Settle loan" panel={false}>
        <Skeleton className="h-96 w-full" />
      </Page>
    )
  }

  if (!app) {
    return (
      <Page title="Settle loan">
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't open this loan"
          description={
            error instanceof Error ? error.message : 'Check your connection, then try again.'
          }
          action={
            <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
              Back to settlements
            </Link>
          }
        />
      </Page>
    )
  }

  return (
    <Page
      title={app.settlement ? 'Loan settled' : 'Settle loan'}
      bandAside={
        <div className="rounded-xl bg-white/15 px-4 py-2 ring-1 ring-white/30 backdrop-blur-sm">
          <span className="block text-left leading-tight">
            <span className="block text-xs font-medium text-white">Loan eligibility no.</span>
            <span className="block text-xl font-bold tracking-wider text-white tabular-nums">
              {app.reference}
            </span>
          </span>
        </div>
      }
      panel={false}
    >
      {app.stage !== 'BOOKED' ? (
        <section className="rounded-lg border border-border bg-surface">
          <EmptyState
            icon={<CircleAlert />}
            title="This loan can't be settled yet"
            description="A loan is settled once the bank has booked it."
            action={
              <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
                Back to settlements
              </Link>
            }
          />
        </section>
      ) : (
        <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,28rem)]">
          <LoanDetails app={app} />
          {app.settlement ? <Settled app={app} /> : <SettleForm app={app} />}
        </div>
      )}
    </Page>
  )
}

/** The loan's key details, as on the "Thank you for your purchase" receipt */
function LoanDetails({ app }: { app: Application }) {
  const { plan } = app
  const rows: { label: string; value: ReactNode }[] = []
  if (app.booking?.loanAccountNo)
    rows.push({ label: 'Loan account', value: app.booking.loanAccountNo })
  rows.push({ label: 'Customer', value: app.customer.accountName })
  rows.push({ label: 'Product', value: app.product.name })
  rows.push({
    label: 'IMEI number',
    value: app.device?.imei ?? <span className="font-normal text-muted">Not recorded</span>,
  })
  rows.push({
    label: 'Bank',
    value: (
      <span className="inline-flex items-center gap-2">
        <BankBadge bank={app.bank} className="h-8 w-[72px] border border-border" />
        {app.bank.name}
      </span>
    ),
  })
  rows.push({ label: 'MRP', value: rs(plan.mrpPaisa) })
  rows.push({ label: 'Down payment paid', value: rs(plan.downPaymentPaisa) })
  rows.push({ label: 'Loan amount', value: rs(plan.loanPaisa) })
  rows.push({ label: 'Installments', value: `${plan.tenure} × ${approxRs(plan.emiPaisa)}` })
  if (app.booking?.bookedAt) {
    rows.push({ label: 'Approved at', value: formatTransactionDate(app.booking.bookedAt) })
  }

  return (
    <section className="rounded-lg border border-border bg-surface p-5">
      <h2 className="mb-3 text-lg font-semibold">Loan details</h2>
      <div className="mb-4 flex items-center justify-between gap-4 rounded-md bg-brand-gradient px-4 py-3 text-white">
        <span className="font-medium">Settlement amount</span>
        <span className="text-2xl font-bold tabular-nums">{rs(plan.loanPaisa)}</span>
      </div>
      <Receipt rows={rows} />
    </section>
  )
}

function SettleForm({ app }: { app: Application }) {
  const run = useLoanAction()
  const navigate = useNavigate()
  const [file, setFile] = useState<File | null>(null)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const settle = async () => {
    if (!file || saving) return
    setSaving(true)
    setError(null)
    try {
      await run(() => loansApi.settle(app.id, file.name))
      toast.success(`Loan ${app.reference} settled`)
      void navigate({ to: BACK })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'The loan couldn’t be settled. Try again.')
      setSaving(false)
    }
  }

  return (
    <section className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-5">
      <div>
        <h2 className="text-lg font-semibold">VAT bill</h2>
        <p className="mt-1 text-sm text-muted">
          Upload the VAT bill for this sale to settle the loan.
        </p>
      </div>
      <VatBillField file={file} onChange={setFile} disabled={saving} />
      {error && <Notice tone="danger">{error}</Notice>}
      <div className="flex gap-2">
        <Link to={BACK} className={buttonVariants({ variant: 'outline', className: 'flex-[35]' })}>
          Cancel
        </Link>
        <Button
          className="flex-[65]"
          disabled={!file}
          loading={saving}
          onClick={() => void settle()}
        >
          Settle
        </Button>
      </div>
    </section>
  )
}

function Settled({ app }: { app: Application }) {
  const s = app.settlement
  if (!s) return null
  return (
    <section className="flex flex-col items-center gap-3 rounded-lg border border-border bg-surface p-6 text-center">
      <span className="grid size-12 place-items-center rounded-full bg-success text-white">
        <CircleCheck aria-hidden className="size-6" />
      </span>
      <h2 className="text-lg font-semibold">Settled</h2>
      <p className="text-sm text-muted">Settled {formatTransactionDate(s.settledAt)}</p>
      <p className="flex max-w-full items-center gap-2 rounded-md border border-border px-3 py-2 text-sm font-medium">
        <FileText aria-hidden className="size-4 shrink-0 text-primary" />
        <span className="truncate">{s.billFileName}</span>
      </p>
      <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
        Back to settlements
      </Link>
    </section>
  )
}
