import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { ArrowLeft, CircleAlert, CircleCheck, Download, FileText } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import {
  applicationQueryOptions,
  BankBadge,
  DEMO_MERCHANT,
  DocumentField,
  lendingBanksQueryOptions,
  DOWN_PAYMENT_MODE_LABELS,
  loansApi,
  Notice,
  pct,
  rs,
  SERVICE_FEE_BPS,
  settlementOf,
  useLoanAction,
  VAT_BPS,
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

/**
 * Settlement Details, as in the demo: the loan's numbers, product, service fee, down payment and
 * the amount the store is settled, then the signed Delivery Order Invoice and the VAT bill.
 */
function SettlePage() {
  const { applicationId } = Route.useParams()
  const { data: app, error, isPending } = useQuery(applicationQueryOptions(applicationId))

  if (isPending) {
    return (
      <Page title="Settlement Details" panel={false}>
        <Skeleton className="h-96 w-full" />
      </Page>
    )
  }

  if (!app) {
    return (
      <Page title="Settlement Details">
        <EmptyState
          icon={<CircleAlert />}
          title="This Loan Doesn’t Exist"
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

  if (app.stage !== 'BOOKED' || !app.booking) {
    return (
      <Page title="Settlement Details">
        <EmptyState
          icon={<CircleAlert />}
          title="This Loan Isn’t Booked Yet"
          description="A loan can be settled once the bank has booked it."
          action={
            <Link
              to="/digital-lending/loans/applications/$applicationId"
              params={{ applicationId: app.id }}
              className={buttonVariants({ variant: 'outline' })}
            >
              Open the application
            </Link>
          }
        />
      </Page>
    )
  }

  const money = settlementOf(app.plan.loanPaisa, app.downPayment?.qrPaisa ?? 0)

  return (
    <Page title="Settlement Details" panel={false}>
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,26rem)]">
        <SettlementDetails app={app} money={money} />
        {app.settlement ? (
          <Settled app={app} />
        ) : (
          <SettleForm app={app} settlementPaisa={money.settlementPaisa} />
        )}
      </div>
    </Page>
  )
}

interface Row {
  label: string
  value: ReactNode
  /** Indented, under the row above */
  sub?: boolean
}

/** A titled group of label–value rows */
function DetailGroup({ title, rows }: { title: string; rows: Row[] }) {
  return (
    <div>
      <h3 className="mb-1.5 text-xs font-semibold tracking-wide text-muted uppercase">{title}</h3>
      <dl className="divide-y divide-rule rounded-md border border-border text-sm">
        {rows.map((row) => (
          <div
            key={row.label}
            className={`flex items-baseline justify-between gap-4 px-4 py-2 ${row.sub ? 'pl-8 text-muted' : ''}`}
          >
            <dt className={row.sub ? '' : 'text-muted'}>{row.label}</dt>
            <dd className="text-right font-medium tabular-nums">{row.value}</dd>
          </div>
        ))}
      </dl>
    </div>
  )
}

function SettlementDetails({
  app,
  money,
}: {
  app: Application
  money: ReturnType<typeof settlementOf>
}) {
  const { plan } = app
  const dp = app.downPayment
  const discount = plan.discountPaisa ?? 0
  const deviceLabel = app.device?.label ?? app.product.deviceLabel ?? 'IMEI Number'
  const account = DEMO_MERCHANT.settlementAccount
  // The settlement account's bank comes from the banks fetched from LOS: the merchant's own
  // when it's in that list, otherwise the first one A–Z
  const { data: bankList } = useQuery(lendingBanksQueryOptions)
  const fetched = [...(bankList ?? [])].sort((x, y) => x.name.localeCompare(y.name))
  const accountBank =
    fetched.find((b) => b.code.toUpperCase() === account.bankCode) ?? fetched[0] ?? null
  const notRecorded = <span className="font-normal text-muted">Not recorded</span>

  return (
    <section className="flex flex-col gap-5 rounded-lg border border-border bg-surface p-5">
      <DetailGroup
        title="References"
        rows={[
          { label: 'Application No.', value: app.reference },
          { label: 'Loan Eligibility No.', value: app.eligibilityNo ?? '–' },
          { label: 'Pre-Approval No.', value: app.offer?.preApprovalNo ?? '–' },
          { label: 'Delivery Order Invoice No.', value: app.booking?.deliveryInvoiceNo ?? '–' },
          ...(dp?.cashReceiptNo ? [{ label: 'Cash Receipt No.', value: dp.cashReceiptNo }] : []),
        ]}
      />
      <DetailGroup
        title="Product"
        rows={[
          { label: 'Product', value: app.product.name },
          {
            label: deviceLabel,
            value:
              app.device?.imei ??
              (app.deviceWaiver ? (
                <span className="text-warning">Sold without IMEI (commission paid directly)</span>
              ) : (
                notRecorded
              )),
          },
          { label: 'MRP', value: rs(plan.mrpPaisa) },
          ...(discount > 0 ? [{ label: 'Discount', value: rs(discount) }] : []),
        ]}
      />
      <DetailGroup
        title="Loan"
        rows={[
          {
            label: `EMI Loan Amount (${pct(plan.financeBps)} Financed)`,
            value: rs(plan.loanPaisa),
          },
        ]}
      />
      <DetailGroup
        title="Service Fee"
        rows={[
          {
            label: `Service Fee (${pct(SERVICE_FEE_BPS)} of the EMI Loan Amount)`,
            value: rs(money.serviceFeePaisa),
          },
          { label: `VAT on Service Fee (${pct(VAT_BPS)})`, value: rs(money.vatPaisa) },
        ]}
      />
      <DetailGroup
        title="Down Payment"
        rows={[
          {
            label: `Down Payment Amount (${pct(10_000 - plan.financeBps)})`,
            value: rs(plan.downPaymentPaisa),
          },
          { label: 'Paid By', value: dp ? DOWN_PAYMENT_MODE_LABELS[dp.mode] : '–', sub: true },
          ...(dp && dp.cashPaisa > 0
            ? [{ label: 'Cash at the Counter', value: rs(dp.cashPaisa), sub: true }]
            : []),
          ...(dp && dp.qrPaisa > 0
            ? [{ label: 'Mobile Banking (QR)', value: rs(dp.qrPaisa), sub: true }]
            : []),
        ]}
      />
      <div className="rounded-md bg-highlight text-sm text-highlight-ink">
        <dl className="pt-3">
          {[
            { label: 'EMI Loan Amount', value: rs(money.loanPaisa) },
            ...(money.qrPaisa > 0
              ? [{ label: 'Down Payment by Mobile Banking (QR)', value: `+ ${rs(money.qrPaisa)}` }]
              : []),
            {
              label: `Service Fee (${pct(SERVICE_FEE_BPS)})`,
              value: `− ${rs(money.serviceFeePaisa)}`,
            },
            { label: `VAT on Service Fee (${pct(VAT_BPS)})`, value: `− ${rs(money.vatPaisa)}` },
          ].map((row) => (
            <div key={row.label} className="flex items-baseline justify-between gap-4 px-4 py-1">
              <dt>{row.label}</dt>
              <dd className="text-right font-medium tabular-nums">{row.value}</dd>
            </div>
          ))}
        </dl>
        <div className="flex items-baseline justify-between gap-4 px-4 pt-2 pb-3">
          <span className="font-semibold">Settlement Amount</span>
          <span className="text-xl font-bold tabular-nums">{rs(money.settlementPaisa)}</span>
        </div>
      </div>

      <DetailGroup
        title="Merchant Settlement Account"
        rows={[
          {
            label: 'Bank',
            value: accountBank ? (
              <span className="inline-flex items-center gap-2">
                <BankBadge bank={accountBank} className="h-8 w-[72px] border border-border" />
                {accountBank.name}
              </span>
            ) : (
              <span className="font-normal text-muted">Loading…</span>
            ),
          },
          { label: 'Account Name', value: account.accountName },
          { label: 'Account Number', value: account.accountNumber },
          { label: 'Branch', value: account.branch },
        ]}
      />
    </section>
  )
}

/** Upload the signed Delivery Order Invoice and the VAT bill, then settle */
function SettleForm({ app, settlementPaisa }: { app: Application; settlementPaisa: number }) {
  const run = useLoanAction()
  const navigate = useNavigate()
  const [doi, setDoi] = useState<File | null>(null)
  const [bill, setBill] = useState<File | null>(null)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const settle = async () => {
    if (saving) return
    if (!doi || !bill) {
      setError(!doi ? 'Upload the signed delivery order invoice.' : 'Upload the VAT bill.')
      return
    }
    setSaving(true)
    setError(null)
    try {
      await run(() => loansApi.settle(app.id, { doi, bill }))
      toast.success(`${app.booking?.deliveryInvoiceNo ?? app.reference} settled`)
      void navigate({ to: BACK })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'The loan couldn’t be settled. Try again.')
      setSaving(false)
    }
  }

  return (
    <section className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-5 lg:sticky lg:top-[72px]">
      <div>
        <h2 className="text-lg font-semibold">Documents</h2>
        <p className="mt-1 text-sm text-muted">
          Upload the signed delivery order invoice and the VAT bill for this sale, then settle.
        </p>
      </div>
      <DocumentField
        title="Delivery Order Invoice (Signed)"
        what="the signed delivery order invoice"
        file={doi}
        onChange={(f) => {
          setDoi(f)
          setError(null)
        }}
        disabled={saving}
      />
      <DocumentField
        title="VAT Bill"
        what="the VAT bill"
        file={bill}
        onChange={(f) => {
          setBill(f)
          setError(null)
        }}
        disabled={saving}
      />
      {error && <Notice tone="danger">{error}</Notice>}
      <div className="flex gap-2">
        <Link to={BACK} className={buttonVariants({ variant: 'outline', className: 'flex-[35]' })}>
          Cancel
        </Link>
        <Button className="flex-[65]" loading={saving} onClick={() => void settle()}>
          {saving ? 'Settling…' : `Settle ${rs(settlementPaisa)}`}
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
      <p className="text-sm text-muted">
        Settled {formatTransactionDate(s.settledAt)}
        {s.settledBy && ` by ${s.settledBy}`}
      </p>
      <DocumentLink app={app} kind="doi" title="Delivery Order Invoice" fileName={s.doiFileName} />
      <DocumentLink app={app} kind="vat-bill" title="VAT Bill" fileName={s.billFileName} />
      <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
        <ArrowLeft aria-hidden />
        Back to settlements
      </Link>
    </section>
  )
}

/** Downloads a settled loan's document; it needs sign-in, so it can't be a plain link */
function DocumentLink({
  app,
  kind,
  title,
  fileName,
}: {
  app: Application
  kind: 'doi' | 'vat-bill'
  title: string
  fileName: string
}) {
  const [busy, setBusy] = useState(false)
  const open = async () => {
    setBusy(true)
    try {
      await loansApi.downloadDocument(app.id, kind, fileName)
    } catch (e) {
      toast.error(
        e instanceof Error ? e.message : 'The document couldn’t be downloaded. Try again.',
      )
    } finally {
      setBusy(false)
    }
  }
  return (
    <button
      type="button"
      onClick={() => void open()}
      disabled={busy}
      title={`Download ${fileName}`}
      className="flex w-full max-w-sm cursor-pointer items-center gap-2 rounded-md border border-border px-3 py-2 text-left text-sm hover:bg-accent disabled:cursor-wait disabled:opacity-70"
    >
      <FileText aria-hidden className="size-4 shrink-0 text-primary" />
      <span className="min-w-0 flex-1">
        <span className="block font-medium">{title}</span>
        <span className="block truncate text-muted">{fileName}</span>
      </span>
      <Download aria-hidden className="size-4 shrink-0 text-muted" />
    </button>
  )
}
