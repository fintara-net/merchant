import { useQuery } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import { useEffect, type ReactNode } from 'react'
import { Logo } from '@/components/brand/logo'
import { Button } from '@/components/ui/button'
import { sessionQueryOptions } from '@/features/auth/api'
import { formatTransactionDate } from '@/features/transactions'
import { cn } from '@/lib/utils'
import { pct, rs } from '../format'
import { DOWN_PAYMENT_MODE_LABELS, PAYMENT_METHOD_LABELS } from '../labels'
import { BankBadge } from './bank-badge'
import { StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

interface Row {
  label: string
  value: ReactNode
  /** Indented, under the row above */
  sub?: boolean
  /** A total: the whole row in bold */
  strong?: boolean
}

/** A titled group of rows on the invoice */
function InvoiceGroup({ title, rows }: { title: string; rows: Row[] }) {
  return (
    <div className="w-full text-left">
      <h3 className="mb-1.5 text-xs font-semibold tracking-wide text-muted uppercase print:mb-0.5">
        {title}
      </h3>
      <dl className="divide-y divide-rule rounded-md border border-border text-sm print:text-[9.5pt] print:leading-tight">
        {rows.map((row) => (
          <div
            key={row.label}
            className={cn(
              'flex items-baseline justify-between gap-4 px-4 py-2 print:py-0.5',
              row.sub && 'pl-8 text-muted',
              row.strong && 'font-semibold',
            )}
          >
            <dt className={cn(!row.sub && !row.strong && 'text-muted')}>{row.label}</dt>
            <dd className={cn('text-right tabular-nums', !row.strong && 'font-medium')}>
              {row.value}
            </dd>
          </div>
        ))}
      </dl>
    </div>
  )
}

/**
 * The bank booked the loan: "Thank You for Your Purchase!" and the Delivery Order Invoice, as in
 * the demo. The store prints it, and the seller and the buyer sign it.
 */
export function DoneStep({ app }: StepProps) {
  const { plan } = app
  const dp = app.downPayment
  // By VCC: the EMIs and down payment as for a loan, but no loan numbers or customer account
  const vcc = app.paymentMethod === 'VCC'
  const customerName = vcc ? '' : app.customer.accountName
  const first = app.instalments[0]
  const last = app.instalments.at(-1)
  const discount = plan.discountPaisa ?? 0
  const deviceLabel = app.device?.label ?? app.product.deviceLabel ?? 'IMEI Number'

  // The seller is the sale's merchant. Its address and phone come with the sign-in, so they show
  // only to that merchant's own users, and only when it has them
  const { data: user } = useQuery(sessionQueryOptions)
  const own = user?.organisation?.id === app.store.id ? user.organisation : null
  const sellerRows: Row[] = [{ label: 'Name', value: app.store.name }]
  if (app.store.code) sellerRows.push({ label: 'Merchant ID', value: app.store.code })
  if (own?.address) sellerRows.push({ label: 'Address', value: own.address })
  if (own?.phoneNumber) sellerRows.push({ label: 'Phone', value: own.phoneNumber })

  // A saved PDF is named after the page title: the invoice number while printing
  const invoiceNo = app.booking?.deliveryInvoiceNo
  useEffect(() => {
    if (!invoiceNo) return
    const title = document.title
    const before = () => (document.title = invoiceNo)
    const after = () => (document.title = title)
    window.addEventListener('beforeprint', before)
    window.addEventListener('afterprint', after)
    return () => {
      window.removeEventListener('beforeprint', before)
      window.removeEventListener('afterprint', after)
      after()
    }
  }, [invoiceNo])

  const downPaymentRows: Row[] = [
    {
      label: `Down Payment Paid (${pct(10_000 - plan.financeBps)})`,
      value: rs(plan.downPaymentPaisa),
    },
  ]
  if (dp) {
    downPaymentRows.push({
      label: 'Paid By',
      value: vcc ? 'Fonepay VCC (QR)' : DOWN_PAYMENT_MODE_LABELS[dp.mode],
      sub: true,
    })
    if (dp.cashPaisa > 0) {
      downPaymentRows.push({ label: 'Cash Amount', value: rs(dp.cashPaisa), sub: true })
      if (dp.cashReceiptNo) {
        downPaymentRows.push({ label: 'Cash Receipt No.', value: dp.cashReceiptNo, sub: true })
      }
    }
    if (dp.qrPaisa > 0 && !vcc) {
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
        {vcc ? (
          <p className="text-sm text-muted">
            The down payment of{' '}
            <span className="font-semibold text-foreground">{rs(plan.downPaymentPaisa)}</span> was
            paid by Fonepay VCC. The Fonepay VCC pays {plan.tenure} EMIs of {rs(plan.emiPaisa)}{' '}
            through {app.bank.name}.
          </p>
        ) : (
          <p className="text-sm text-muted">
            Congratulations, {app.customer.accountName}. Your BNPL EMI from{' '}
            <span className="font-semibold text-foreground">{app.bank.name}</span> is now active.
          </p>
        )}
      </div>

      {/* Invoice heading: its name, number and date in the centre, OneBNPL and the bank either side
          (on phones the logos go above) */}
      <div className="grid w-full grid-cols-2 items-center gap-x-4 gap-y-3 border-b border-border pb-4 sm:grid-cols-[1fr_auto_1fr] print:pb-2">
        <Logo className="h-4 justify-self-start" />
        <div className="order-last col-span-2 text-center sm:order-none sm:col-span-1">
          <h2 className="text-lg font-semibold">Delivery Order Invoice</h2>
          <p className="text-sm font-medium tabular-nums">
            No. {app.booking?.deliveryInvoiceNo ?? '–'}
          </p>
          <p className="text-xs text-muted">
            {app.booking?.bookedAt ? formatTransactionDate(app.booking.bookedAt) : ''}
          </p>
        </div>
        <BankBadge bank={app.bank} className="h-9 w-20 justify-self-end border border-border" />
      </div>

      <InvoiceGroup
        title="References"
        rows={
          vcc
            ? [
                { label: 'Application No.', value: app.reference },
                { label: 'Payment Method', value: PAYMENT_METHOD_LABELS.VCC },
              ]
            : [
                { label: 'Application No.', value: app.reference },
                { label: 'Payment Method', value: PAYMENT_METHOD_LABELS.LOAN },
                { label: 'Loan Eligibility No.', value: app.eligibilityNo ?? '–' },
                { label: 'Pre-Approval No.', value: app.offer?.preApprovalNo ?? '–' },
                {
                  label: `Loan Account No. (${app.bank.name})`,
                  value: app.booking?.loanAccountNo ?? '–',
                },
              ]
        }
      />
      <InvoiceGroup title="Seller Details" rows={sellerRows} />
      {/* A VCC sale has no customer details */}
      {!vcc && (
        <InvoiceGroup
          title="Buyer Details"
          rows={[
            { label: 'Name', value: app.customer.accountName },
            { label: 'Mobile Number', value: app.customer.mobileMasked },
          ]}
        />
      )}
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
          ...(discount > 0 ? [{ label: 'Discount', value: `- ${rs(discount)}` }] : []),
          {
            label: 'Total Price After Discount',
            value: rs(plan.mrpPaisa - discount),
            strong: true,
          },
        ]}
      />
      {/* The EMIs and the down payment */}
      <InvoiceGroup
        title="EMI"
        rows={[
          {
            label: `EMI Loan Amount (${pct(plan.financeBps)} Financed)`,
            value: rs(plan.loanPaisa),
          },
          { label: 'Number of EMIs', value: String(plan.tenure) },
          // No interest is charged, so each installment is all principal
          { label: 'EMI Principal (per Month)', value: rs(plan.emiPaisa) },
          { label: 'EMI Interest (0%)', value: rs(0) },
          { label: 'Monthly Installment', value: rs(plan.emiPaisa) },
          // Rounding goes on the last one
          ...(plan.lastEmiPaisa !== plan.emiPaisa
            ? [{ label: 'Last Installment', value: rs(plan.lastEmiPaisa) }]
            : []),
          { label: 'First Installment Due', value: first?.dueDate ?? '–' },
          { label: 'Last Installment Due', value: last?.dueDate ?? '–' },
          ...(vcc ? [{ label: 'EMIs Paid By', value: 'Fonepay VCC' }] : []),
        ]}
      />
      <InvoiceGroup title="Down Payment" rows={downPaymentRows} />

      {/* The buyer's agreement, as in the demo but without a tick box: signing confirms it. Kept on
          one page with the signatures; a VCC sale has no buyer's name to put in it */}
      <div className="w-full break-inside-avoid text-left text-sm">
        <p className="rounded-lg border border-border bg-surface-sunken px-3.5 py-3 print:bg-transparent print:px-2.5 print:py-1.5 print:text-[9.5pt] print:leading-snug">
          {vcc ? (
            <>
              I hereby agree to the terms and conditions of this purchase by Fonepay VCC arranged
              through OneBNPL, including {plan.tenure} EMIs of {rs(plan.emiPaisa)} through{' '}
              {app.bank.name}
            </>
          ) : (
            <>
              I, <span className="font-semibold">{app.customer.accountName}</span>, hereby agree to
              the terms and conditions of the BNPL EMI from {app.bank.name} arranged through
              OneBNPL, including paying {plan.tenure} EMIs of {rs(plan.emiPaisa)}
            </>
          )}
          {first && last ? ` from ${first.dueDate} to ${last.dueDate}` : ''}.
        </p>
        {/* Signed on the printed invoice */}
        <div className="grid grid-cols-2 gap-12 print:gap-24">
          <Signature label="Seller’s Signature" name={app.store.name} />
          <Signature label="Buyer’s Signature" name={customerName} />
        </div>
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
      <div className="h-20 border-b border-foreground/60 print:h-[25mm]" />
      <p className="mt-1.5 font-medium">{label}</p>
      <p className="text-xs text-muted">{name}</p>
    </div>
  )
}
