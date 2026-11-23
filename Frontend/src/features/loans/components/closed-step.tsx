import { useNavigate } from '@tanstack/react-router'
import { CircleAlert } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { applicationDraft } from '../draft'
import { Notice, Receipt, StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

/** Rejected by the bank, or cancelled. After a rejection the store can offer another bank. */
export function ClosedStep({ app, announce }: StepProps & { announce: boolean }) {
  const navigate = useNavigate()
  const rejected = app.stage === 'REJECTED'
  // The step is shown fresh for each stage, so a rejection that just arrived opens the popup
  const [popup, setPopup] = useState(rejected && announce)

  const tryAnotherBank = () => {
    applicationDraft.retry({
      kind: 'retry',
      productId: app.product.id,
      tenure: app.plan.tenure,
      accountName: app.customer.accountName,
      excludeBankId: app.bank.id,
    })
    void navigate({ to: '/digital-lending/loans/apply' })
  }
  const startNew = () => {
    applicationDraft.clear()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  return (
    <>
      <StepCard narrow>
        <StepIcon tone="danger">
          <CircleAlert />
        </StepIcon>
        <h2 className="text-xl font-semibold">
          {rejected
            ? `${app.bank.name} didn’t approve this application`
            : 'This application is closed'}
        </h2>
        {app.closeReasonText && <p className="text-sm text-muted">{app.closeReasonText}</p>}
        {app.bankMessage && (
          <p className="text-sm text-muted">Message from the bank: {app.bankMessage}</p>
        )}
        {app.closeReason === 'BOOKING_FAILED' && (
          <Notice tone="warning">Don’t hand over the product.</Notice>
        )}
        <Receipt
          rows={[
            { label: 'Loan eligibility no.', value: app.reference },
            { label: 'Product', value: app.product.name },
            { label: 'Customer', value: app.customer.accountName },
            { label: 'Bank', value: app.bank.name },
            { label: 'Status', value: app.stageLabel },
          ]}
        />
        <div className="flex flex-wrap justify-center gap-2">
          {rejected && <Button onClick={tryAnotherBank}>Try another bank</Button>}
          <Button variant={rejected ? 'outline' : 'primary'} onClick={startNew}>
            Start a new application
          </Button>
        </div>
      </StepCard>

      <Dialog
        open={popup}
        onClose={() => setPopup(false)}
        title="Loan not approved"
        description={`${app.bank.name} didn’t approve the loan for ${app.customer.accountName}. You can offer the customer another partner bank.`}
        footer={
          <>
            <Button variant="outline" onClick={() => setPopup(false)}>
              Close
            </Button>
            <Button onClick={tryAnotherBank} autoFocus>
              Try another bank
            </Button>
          </>
        }
      />
    </>
  )
}
