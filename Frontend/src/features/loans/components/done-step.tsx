import { useQuery } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import type { ReactNode } from 'react'
import onebnplLogo from '@/assets/brand/onebnpl-logo.png'
import { Button } from '@/components/ui/button'
import { sessionQueryOptions } from '@/features/auth/api'
import { formatTransactionDate } from '@/features/transactions'
import { cn } from '@/lib/utils'
import { pct, rs } from '../format'
import { DOWN_PAYMENT_MODE_LABELS } from '../labels'
import { DEMO_MERCHANT } from '../merchant'
import { BankBadge } from './bank-badge'
import { StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

interface Row {
  label: string
  value: ReactNode
  /** Indented, under the row above */
  sub?: boolean
}

/** A titled group of rows on the invoice */
function InvoiceGroup({ title, rows }: { title: string; rows: Row[] }) {
  return (
    <div className="w-full text-left">
      <h3 className="mb-1.5 text-xs font-semibold tracking-wide text-muted uppercase">{title}</h3>
      <dl className="divide-y divide-rule rounded-md border border-border text-sm">
        {rows.map((row) => (
          <div
            key={row.label}
            className={cn(
              'flex items-baseline justify-between gap-4 px-4 py-2',
              row.sub && 'pl-8 text-muted',
            )}
          >
            <dt className={cn(!row.sub && 'text-muted')}>{row.label}</dt>
            <dd className="text-right font-medium tabular-nums">{row.value}</dd>
          </div>
        ))}
      </dl>
    </div>
  )
}

/**
 * The bank booked the loan: "Thank You for Your Purchase!" and the Delivery Order Invoice, as in
 * the demo. The store prints it, and the merchant and the customer sign it.
 */
export function DoneStep({ app }: StepProps) {
  const { plan } = app
  const dp = app.downPayment
  const first = app.instalments[0]
  const last = app.instalments.at(-1)
  const discount = plan.discountPaisa ?? 0
  const deviceLabel = app.device?.label ?? app.product.deviceLabel ?? 'IMEI Number'

  // The signed-in merchant's own details when there are some; otherwise the demo store's
  const { data: user } = useQuery(sessionQueryOptions)
  const merchant = {
    name: user?.organisation?.name ?? DEMO_MERCHANT.name,
    phone: user?.organisation?.phoneNumber ?? DEMO_MERCHANT.phone,
    address: user?.organisation?.address ?? DEMO_MERCHANT.address,
  }

  const downPaymentRows: Row[] = [
    {
      label: `Down Payment Paid (${pct(10_000 - plan.financeBps)})`,
      value: rs(plan.downPaymentPaisa),
    },
  ]
  if (dp) {
    downPaymentRows.push({ label: 'Paid By', value: DOWN_PAYMENT_MODE_LABELS[dp.mode], sub: true })
    if (dp.cashPaisa > 0) {
      downPaymentRows.push({ label: 'Cash Amount', value: rs(dp.cashPaisa), sub: true })
      if (dp.cashReceiptNo) {
        downPaymentRows.push({ label: 'Cash Receipt No.', value: dp.cashReceiptNo, sub: true })
      }
    }
    if (dp.qrPaisa > 0) {
      downPaymentRows.push({ label: 'Mobile Banking Amount', value: rs(dp.qrPaisa), sub: true })
    }
  }

  return (
    // Printing shows only this card: the invoice and the signatures
    <StepCard narrow className="print-area">
      <div className="contents print:hidden">
        <StepIcon tone="success">
          <CircleCheck />
        </StepIcon>
        <h2 className="text-xl font-semibold">Thank You for Your Purchase!</h2>
        <p className="text-sm text-muted">
          Congratulations, {app.customer.accountName}. Your EMI loan from{' '}
          <span className="font-semibold text-foreground">{app.bank.name}</span> is now active.
        </p>
      </div>

      {/* Invoice heading: OneBNPL and the bank, the invoice number and date */}
      <div className="flex w-full flex-wrap items-center justify-between gap-4 border-b border-border pb-4 text-left">
        <div className="flex items-center gap-3">
          <img src={onebnplLogo} alt="OneBNPL" width={906} height={96} className="h-4 w-auto" />
          <BankBadge bank={app.bank} className="h-9 w-20 border border-border" />
        </div>
        <div className="text-right">
          <h2 className="text-lg font-semibold">Delivery Order Invoice</h2>
          <p className="text-sm font-medium tabular-nums">
            No. {app.booking?.deliveryInvoiceNo ?? '–'}
          </p>
          <p className="text-xs text-muted">
            {app.booking?.bookedAt ? formatTransactionDate(app.booking.bookedAt) : ''}
          </p>
        </div>
      </div>

      <InvoiceGroup
        title="References"
        rows={[
          { label: 'Application No.', value: app.reference },
          { label: 'Loan Eligibility No.', value: app.eligibilityNo ?? '–' },
          { label: 'Pre-Approval No.', value: app.offer?.preApprovalNo ?? '–' },
          {
            label: `Loan Account No. (${app.bank.name})`,
            value: app.booking?.loanAccountNo ?? '–',
          },
        ]}
      />
      <InvoiceGroup
        title="Merchant and Customer"
        rows={[
          { label: 'Name', value: merchant.name },
          { label: 'TPIN', value: DEMO_MERCHANT.tpin },
          {
            label: 'Address',
            value: (
              <span className="block">
                {merchant.address}
                {merchant.phone && (
                  <span className="block text-xs font-normal text-muted">
                    Phone {merchant.phone}
                  </span>
                )}
              </span>
            ),
          },
          {
            label: 'Customer',
            value: (
              <span className="block">
                {app.customer.accountName}
                <span className="block text-xs font-normal text-muted">
                  Mobile {app.customer.mobileMasked}
                </span>
              </span>
            ),
          },
        ]}
      />
      <InvoiceGroup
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
                <span className="font-normal text-muted">Not recorded</span>
              )),
          },
          { label: 'MRP', value: rs(plan.mrpPaisa) },
          ...(discount > 0 ? [{ label: 'Discount', value: rs(discount) }] : []),
        ]}
      />
      <InvoiceGroup
        title="EMI"
        rows={[
          {
            label: `EMI Loan Amount (${pct(plan.financeBps)} Financed)`,
            value: rs(plan.loanPaisa),
          },
          { label: 'Number of EMIs', value: String(plan.tenure) },
          {
            label: 'Monthly Installment',
            value: rs(plan.emiPaisa),
          },
          { label: 'First Installment Due', value: first?.dueDate ?? '–' },
          { label: 'Last Installment Due', value: last?.dueDate ?? '–' },
        ]}
      />
      <InvoiceGroup title="Down Payment" rows={downPaymentRows} />

      {/* The customer's agreement, as in the demo but without a tick box: signing confirms it */}
      <p className="w-full rounded-lg border border-border bg-surface-sunken px-3.5 py-3 text-left text-sm print:bg-transparent print:px-2.5 print:py-1.5 print:text-[9.5pt] print:leading-snug">
        I, <span className="font-semibold">{app.customer.accountName}</span>, hereby agree to the
        terms and conditions of the EMI loan from {app.bank.name} arranged through OneBNPL,
        including paying {plan.tenure} EMIs of {rs(plan.emiPaisa)}
        {first && last ? ` from ${first.dueDate} to ${last.dueDate}` : ''}.
      </p>

      {/* Signed on the printed invoice */}
      <div className="mt-6 grid w-full grid-cols-2 gap-8 text-left text-sm">
        <Signature label="Merchant’s Signature" name={merchant.name} />
        <Signature label="Customer’s Signature" name={app.customer.accountName} />
      </div>

      <div className="flex flex-wrap justify-center gap-2 print:hidden">
        <Button variant="outline" onClick={() => window.print()}>
          Print delivery order invoice
        </Button>
      </div>
    </StepCard>
  )
}

/** A line to sign on, with who signs it */
function Signature({ label, name }: { label: string; name: string }) {
  return (
    <div>
      <div className="h-14 border-b border-foreground/60" />
      <p className="mt-1.5 font-medium">{label}</p>
      <p className="text-xs text-muted">{name}</p>
    </div>
  )
}
