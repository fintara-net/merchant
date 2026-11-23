import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { MessageSquareText } from 'lucide-react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import {
  applicationDraft,
  loanRequestSent,
  Notice,
  Receipt,
  rs,
  StepCard,
  StepIcon,
} from '@/features/loans'

export const Route = createFileRoute('/_app/digital-lending/loans/code-sent')({
  component: CodeSentPage,
})

/**
 * After LOS accepted a loan request and texted the customer a code. The details come from memory
 * (never the address bar or storage), so a reload shows the "start again" message.
 */
function CodeSentPage() {
  const navigate = useNavigate()
  const [sent] = useState(() => loanRequestSent.get())

  const editDetails = () => {
    applicationDraft.restore()
    void navigate({ to: '/digital-lending/loans/apply' })
  }
  const startNew = () => {
    loanRequestSent.clear()
    applicationDraft.clear()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  return (
    <Page title="Verify customer" panel={false}>
      {sent ? (
        <StepCard
          narrow
          footer={
            <>
              <Button variant="outline" onClick={editDetails}>
                Edit details
              </Button>
              <Button variant="ghost" onClick={startNew} className="ml-auto">
                Start a new application
              </Button>
            </>
          }
        >
          <StepIcon>
            <MessageSquareText />
          </StepIcon>
          <h2 className="text-xl font-semibold">Code sent to the customer</h2>
          <p className="text-sm">
            {sent.bankName} texted a 6-digit code to the mobile ending in{' '}
            <span className="font-semibold tabular-nums">{sent.mobileEnd}</span>. Ask the customer
            for it.
          </p>
          <Receipt
            rows={[
              { label: 'Reference no.', value: sent.referenceNumber },
              { label: 'Customer', value: sent.accountName },
              { label: 'Bank', value: sent.bankName },
              { label: 'Product', value: sent.productName },
              { label: 'Down payment', value: rs(sent.downPaymentPaisa) },
              { label: 'Loan amount', value: rs(sent.loanPaisa) },
              { label: 'Plan', value: `${sent.tenure} × ${rs(sent.emiPaisa)}` },
            ]}
          />
          <Notice>
            Entering the code isn&apos;t connected yet. It comes next, with the loan confirmation.
          </Notice>
        </StepCard>
      ) : (
        <StepCard narrow>
          <h2 className="text-xl font-semibold">Nothing to show here</h2>
          <p className="text-sm text-muted">
            This page shows a loan request right after it&apos;s sent. The details aren&apos;t kept
            after the page is reloaded.
          </p>
          <Link to="/digital-lending/loans/apply" className={buttonVariants()}>
            New loan application
          </Link>
        </StepCard>
      )}
    </Page>
  )
}
