import { useNavigate } from '@tanstack/react-router'
import { CircleAlert, Info } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { applicationDraft } from '../draft'
import { Notice, Receipt, StepCard, StepIcon } from './step-ui'
import { type StepProps } from './step-props'

/** What the customer is told when the bank finds them not eligible */
const notEligibleMessage = (bankName: string) =>
  `We’re sorry, but your loan eligibility check with ${bankName} was not successful this time. ` +
  'You can still buy this product on EMI through one of our other partner banks, and our store ' +
  'team will be happy to help.'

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
          {rejected ? `Dear ${app.customer.accountName},` : 'This Application Is Closed'}
        </h2>
        {rejected ? (
          <p className="max-w-md text-sm text-muted">{notEligibleMessage(app.bank.name)}</p>
        ) : (
          <p className="max-w-md text-sm text-muted">
            {app.closeReasonText || 'The application was cancelled.'}
          </p>
        )}
        {!rejected && app.bankMessage && (
          <p className="text-sm text-muted">Message from the bank: {app.bankMessage}</p>
        )}
        {app.closeReason === 'BOOKING_FAILED' && (
          <Notice tone="warning">Don’t hand over the product.</Notice>
        )}
        <Receipt
          rows={[
            { label: 'Application No.', value: app.reference },
            ...(app.eligibilityNo
              ? [{ label: 'Loan Eligibility No.', value: app.eligibilityNo }]
              : []),
            { label: 'Product', value: app.product.name },
            { label: 'Customer', value: app.customer.accountName },
            { label: 'Bank', value: app.bank.name },
            { label: 'Status', value: rejected ? app.stageLabel : 'Cancelled' },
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
        title="Not Eligible Right Now"
        description={`Dear ${app.customer.accountName}, ${notEligibleMessage(app.bank.name)}`}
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
