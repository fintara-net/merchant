import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert } from 'lucide-react'
import { type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import {
  applicationQueryOptions,
  BankBadge,
  DEMO_MERCHANT,
  lendingBanksQueryOptions,
  DOWN_PAYMENT_MODE_LABELS,
  PAYMENT_METHOD_LABELS,
  pct,
  rs,
  SERVICE_FEE_BPS,
  SettlementPanel,
  settlementOf,
  VAT_BPS,
  VccBadge,
  type Application,
} from '@/features/loans'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/settlements/$applicationId')({
  // Anyone who sees Digital Lending can open a settlement; settling it needs "Add"
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_READ),
  component: SettlePage,
})

const BACK = '/digital-lending/settlements'

/**
 * Settlement Details, as in the demo: the loan's numbers, product, service fee, down payment and
 * the amount the store is settled, then the signed Delivery Order Invoice and the VAT bill.
 */
function SettlePage() {
  const { applicationId } = Route.useParams()
  const canSettle = usePermissions().can(PERMISSIONS.LENDING_CREATE)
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
        <SettlementPanel app={app} settlementPaisa={money.settlementPaisa} canSettle={canSettle} />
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
  // By VCC: settled like a loan, but with no eligibility or pre-approval numbers
  const vcc = app.paymentMethod === 'VCC'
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
          { label: 'Mode', value: vcc ? <VccBadge /> : PAYMENT_METHOD_LABELS.LOAN },
          ...(vcc
            ? []
            : [
                { label: 'Loan Eligibility No.', value: app.eligibilityNo ?? '–' },
                { label: 'Pre-Approval No.', value: app.offer?.preApprovalNo ?? '–' },
              ]),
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
      <>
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
            {
              label: 'Paid By',
              value: vcc ? 'Fonepay VCC (QR)' : dp ? DOWN_PAYMENT_MODE_LABELS[dp.mode] : '–',
              sub: true,
            },
            ...(dp && dp.cashPaisa > 0
              ? [{ label: 'Cash at the Counter', value: rs(dp.cashPaisa), sub: true }]
              : []),
            ...(dp && dp.qrPaisa > 0
              ? [{ label: 'Mobile Banking (QR)', value: rs(dp.qrPaisa), sub: true }]
              : []),
          ]}
        />
      </>
      <div className="rounded-md bg-highlight text-sm text-highlight-ink">
        <dl className="pt-3">
          {[
            { label: 'EMI Loan Amount', value: rs(money.loanPaisa) },
            ...(money.qrPaisa > 0
              ? [
                  {
                    label: vcc
                      ? 'Down Payment by Fonepay VCC (QR)'
                      : 'Down Payment by Mobile Banking (QR)',
                    value: `+ ${rs(money.qrPaisa)}`,
                  },
                ]
              : []),
            {
              label: `Service Fee (${pct(SERVICE_FEE_BPS)})`,
              value: `− ${rs(money.serviceFeePaisa)}`,
            },
            {
              label: `VAT on Service Fee (${pct(VAT_BPS)})`,
              value: `− ${rs(money.vatPaisa)}`,
            },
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
