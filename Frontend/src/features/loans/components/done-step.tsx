import { useNavigate } from '@tanstack/react-router'
import { CircleCheck } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { applicationDraft } from '../draft'
import { rs } from '../format'
import { Notice, Receipt, StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

/** The bank booked the loan: the store can hand over the product */
export function DoneStep({ app }: StepProps) {
  const navigate = useNavigate()
  const { plan } = app
  const dp = app.downPayment

  const rows: { label: string; value: string; sub?: boolean }[] = [
    { label: 'Down payment paid', value: rs(plan.downPaymentPaisa) },
  ]
  if (dp && dp.cashPaisa > 0) {
    rows.push({
      label: 'In cash',
      value: `${rs(dp.cashPaisa)}${dp.cashReceiptNo ? ` (receipt ${dp.cashReceiptNo})` : ''}`,
      sub: true,
    })
    rows.push({ label: 'From the mobile app', value: rs(dp.qrPaisa), sub: true })
  }
  rows.push({ label: 'Loan amount', value: rs(plan.loanPaisa) })
  rows.push({
    label: 'Monthly installment',
    value: `${rs(plan.emiPaisa)} × ${plan.tenure}${
      plan.lastEmiPaisa !== plan.emiPaisa ? ` (last ${rs(plan.lastEmiPaisa)})` : ''
    }`,
  })
  if (app.instalments[0]) {
    rows.push({ label: 'First installment due', value: app.instalments[0].dueDate })
  }
  rows.push({ label: 'Interest', value: '0%' })
  rows.push({ label: 'Loan reference', value: app.offer?.loanOfferRef ?? '–' })
  if (app.booking?.loanAccountNo) {
    rows.push({ label: 'Loan account', value: app.booking.loanAccountNo })
  }
  rows.push({ label: 'Application no.', value: app.reference })

  return (
    <StepCard narrow>
      <StepIcon tone="success">
        <CircleCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">Thank you for your purchase!</h2>
      <p className="text-sm text-muted">
        Congratulations, {app.customer.accountName}. Your{' '}
        <span className="font-semibold text-foreground">{app.product.name}</span> is now yours on 0%
        EMI from {app.bank.name}.
      </p>
      <Receipt rows={rows} />
      <p className="text-sm text-muted">
        Monthly installments are debited from account {app.customer.accountNoMasked}. The bank sends
        the loan details by SMS to {app.customer.mobileMasked}.
      </p>
      <Notice tone="success">
        The bank has confirmed the loan. The product can be handed over.
      </Notice>
      <div className="flex flex-wrap justify-center gap-2">
        <Button
          onClick={() => {
            applicationDraft.clear()
            void navigate({ to: '/digital-lending/loans/apply' })
          }}
        >
          Start a new application
        </Button>
        <Button variant="outline" onClick={() => window.print()}>
          Print receipt
        </Button>
      </div>
    </StepCard>
  )
}
