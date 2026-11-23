import { useNavigate } from '@tanstack/react-router'
import { CircleAlert, Info } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { applicationDraft } from '../draft'
import { Notice, Receipt, StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

/** Not eligible at the bank, or cancelled. When not eligible, the store can offer another bank. */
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
        <StepIcon tone={rejected ? 'brand' : 'danger'}>
          {rejected ? <Info /> : <CircleAlert />}
        </StepIcon>
        <h2 className="text-xl font-semibold">
          {rejected
            ? 'Sorry, you’re not eligible for this loan right now'
            : 'This application is closed'}
        </h2>
        {rejected ? (
          <p className="text-sm text-muted">
            {app.bank.name} isn’t able to offer {app.customer.accountName} a loan at the moment. You
            can try another partner bank, or apply again later.
          </p>
        ) : (
          app.closeReasonText && <p className="text-sm text-muted">{app.closeReasonText}</p>
        )}
        {!rejected && app.bankMessage && (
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
        title="Not eligible right now"
        description={`Sorry, ${app.customer.accountName} isn’t eligible for a loan from ${app.bank.name} at the moment. You can offer another partner bank.`}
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
