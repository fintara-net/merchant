import { useNavigate } from '@tanstack/react-router'
import { CircleCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { loansApi } from '../api'
import { applicationDraft } from '../draft'
import { rs } from '../format'
import { BankBadge } from './bank-badge'
import { Notice, StepCard, StepIcon } from './step-ui'
import { errorMessage, type StepProps } from './step-props'

/**
 * The bank approved a lower loan than asked for (partial approval). The store continues with the
 * approved amount, the rest being added to the down payment, or tries another bank.
 */
export function RevisedOfferStep(props: StepProps) {
  const { app, run, reload } = props
  const navigate = useNavigate()
  const [busy, setBusy] = useState<'accept' | 'bank' | null>(null)
  const [error, setError] = useState<string | null>(null)

  const approved = app.offer?.eligibleLoanPaisa ?? app.plan.loanPaisa
  const requested = app.plan.loanPaisa
  const difference = requested - approved

  const accept = async () => {
    setBusy('accept')
    setError(null)
    try {
      await run(() => loansApi.acceptRevisedOffer(app.id))
    } catch (err) {
      setError(errorMessage(err))
      setBusy(null)
      void reload()
    }
  }

  // Closes this application and reopens the form with the same customer, without this bank
  const tryAnotherBank = async () => {
    setBusy('bank')
    try {
      await run(() => loansApi.cancel(app.id, 'EDITED_BY_STORE'))
    } catch {
      // Already closed: nothing to cancel
    }
    applicationDraft.retry({
      kind: 'retry',
      productId: app.product.id,
      tenure: app.plan.tenure,
      accountName: app.customer.accountName,
      excludeBankId: app.bank.id,
      outletId: app.outlet?.id,
    })
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  const footer = (
    <>
      <Button
        variant="outline"
        loading={busy === 'bank'}
        disabled={busy !== null}
        onClick={() => void tryAnotherBank()}
      >
        Try Another Bank
      </Button>
      <Button
        className="ml-auto"
        loading={busy === 'accept'}
        disabled={busy !== null}
        onClick={() => void accept()}
      >
        Continue with {rs(approved)}
      </Button>
    </>
  )

  return (
    <StepCard narrow footer={footer}>
      <StepIcon tone="success">
        <CircleCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">Congratulations, {app.customer.accountName}!</h2>
      <div className="flex w-full flex-col gap-2.5 rounded-md bg-surface-sunken p-4 text-left text-sm leading-7">
        <p>
          We&apos;re pleased to let you know that{' '}
          <span className="inline-flex align-middle">
            <BankBadge bank={app.bank} className="h-10 w-24 border border-border px-1.5" />
            <span className="sr-only">{app.bank.name}</span>
          </span>{' '}
          has partially approved your EMI loan.
        </p>
        <p>
          You&apos;re eligible for a loan of{' '}
          <span className="font-semibold whitespace-nowrap">{rs(approved)}</span> against your
          requested amount of <span className="whitespace-nowrap">{rs(requested)}</span>.
        </p>
        <p>
          The remaining <span className="font-semibold whitespace-nowrap">{rs(difference)}</span>{' '}
          can be paid as a down payment to complete your purchase.
        </p>
        <p>Thank you for choosing ONEBNPL.</p>
      </div>

      {error && <Notice tone="danger">{error}</Notice>}
    </StepCard>
  )
}
