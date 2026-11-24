import { useQuery } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { sessionQueryOptions } from '@/features/auth/api'
import { DOWN_PAYMENT_MODE_LABELS } from '../labels'
import { rs, approxRs } from '../format'
import { Receipt, StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

/** The bank booked the loan: the store can hand over the product */
export function DoneStep({ app }: StepProps) {
  const { plan } = app
  const dp = app.downPayment

  // The merchant signed in; the super admin has none, so the application's store is shown
  const { data: user } = useQuery(sessionQueryOptions)
  const merchantName = user?.organisation?.name ?? app.store.name
  const last = app.instalments.at(-1)

  const rows: { label: string; value: string; sub?: boolean }[] = [
    { label: 'Loan eligibility no.', value: app.reference },
  ]
  if (app.booking?.loanAccountNo) {
    rows.push({ label: 'Loan account', value: app.booking.loanAccountNo })
  }
  rows.push({ label: 'Product', value: app.product.name })
  if (app.device) rows.push({ label: 'IMEI number', value: app.device.imei })
  rows.push({ label: 'Merchant', value: merchantName })
  rows.push({ label: 'MRP', value: rs(plan.mrpPaisa) })
  if (plan.discountPaisa) rows.push({ label: 'Discount', value: `− ${rs(plan.discountPaisa)}` })
  rows.push({ label: 'Down payment paid', value: rs(plan.downPaymentPaisa) })
  if (dp) {
    rows.push({ label: 'Paid by', value: DOWN_PAYMENT_MODE_LABELS[dp.mode], sub: true })
    if (dp.cashPaisa > 0) {
      rows.push({
        label: 'In cash',
        value: `${rs(dp.cashPaisa)}${dp.cashReceiptNo ? ` (receipt ${dp.cashReceiptNo})` : ''}`,
        sub: true,
      })
      rows.push({ label: 'From the mobile app', value: rs(dp.qrPaisa), sub: true })
    }
  }
  rows.push({ label: 'Loan amount', value: rs(plan.loanPaisa) })
  if (plan.serviceFeePaisa) rows.push({ label: 'Service fee', value: rs(plan.serviceFeePaisa) })
  rows.push({ label: 'Number of installments', value: String(plan.tenure) })
  rows.push({
    label: 'Monthly installment',
    value: `${approxRs(plan.emiPaisa)}${
      plan.lastEmiPaisa !== plan.emiPaisa ? ` (last ${rs(plan.lastEmiPaisa)})` : ''
    }`,
  })
  if (app.instalments[0]) {
    rows.push({ label: 'First installment due', value: app.instalments[0].dueDate })
  }
  if (last) rows.push({ label: 'Last installment due', value: last.dueDate })

  return (
    <StepCard narrow>
      <StepIcon tone="success">
        <CircleCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">Thank you for your purchase!</h2>
      <p className="text-sm text-muted">
        Congratulations, {app.customer.accountName}. Your EMI loan from{' '}
        <span className="font-semibold text-foreground">{app.bank.name}</span> is now active.
      </p>
      <Receipt rows={rows} />
      <div className="flex flex-wrap justify-center gap-2">
        <Button variant="outline" onClick={() => window.print()}>
          Print delivery order
        </Button>
      </div>
    </StepCard>
  )
}
