import { useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { loansApi } from '../api'
import { applicationDraft } from '../draft'
import { approxRs, planWithLoan, rs } from '../format'
import { BankBadge } from './bank-badge'
import { CancelApplication } from './cancel-application'
import { Notice, StepCard } from './step-ui'
import { errorMessage, type StepProps } from './step-props'

/**
 * The bank approved a lower loan than asked for (partial approval). The store sees the revised
 * offer and accepts it, cancels, or goes back to choose another product.
 */
export function RevisedOfferStep(props: StepProps) {
  const { app, run, reload } = props
  const navigate = useNavigate()
  const [busy, setBusy] = useState<'accept' | 'product' | null>(null)
  const [error, setError] = useState<string | null>(null)

  const eligible = app.offer?.eligibleLoanPaisa ?? app.plan.loanPaisa
  const revised = planWithLoan(app.plan.mrpPaisa, eligible, app.plan.tenure)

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

  // Closes this application and reopens the form with the same details, to pick another product
  const chooseAnotherProduct = async () => {
    setBusy('product')
    try {
      await run(() => loansApi.cancel(app.id, 'EDITED_BY_STORE'))
    } catch {
      // Already closed: nothing to cancel
    }
    applicationDraft.restore()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  const rows: { label: string; value: string; highlight?: boolean }[] = [
    { label: 'Loan amount', value: rs(revised.loanPaisa) },
    { label: 'Down payment', value: rs(revised.downPaymentPaisa), highlight: true },
    { label: 'Number of installments', value: String(revised.tenure) },
    { label: 'Monthly installment', value: approxRs(revised.emiPaisa) },
  ]

  return (
    <StepCard
      footer={
        <>
          <CancelApplication
            {...props}
            description="The bank’s offer will lapse and the application is closed."
          />
          <Button
            variant="outline"
            loading={busy === 'product'}
            disabled={busy !== null}
            onClick={() => void chooseAnotherProduct()}
          >
            Choose another product
          </Button>
          <span className="flex-1" />
          <Button
            loading={busy === 'accept'}
            disabled={busy !== null}
            onClick={() => void accept()}
          >
            Accept revised offer
          </Button>
        </>
      }
    >
      <div className="flex flex-wrap items-center gap-4">
        <BankBadge bank={app.bank} className="h-14 w-36 border border-border px-3 py-2" />
        <div className="min-w-0">
          <h2 className="text-xl font-semibold">
            You’re eligible for a loan of {rs(eligible)} from {app.bank.name} against the initial
            amount of {rs(app.plan.loanPaisa)}
          </h2>
          <p className="text-base text-muted">{app.product.name}</p>
        </div>
      </div>

      <section className="mt-6 max-w-xl">
        <h3 className="mb-2 text-base font-semibold">Revised offer</h3>
        <dl className="divide-y divide-rule overflow-hidden rounded-lg border border-border text-base">
          {rows.map((r) => (
            <div
              key={r.label}
              className={cn(
                'flex items-center justify-between gap-4 px-5 py-3.5',
                r.highlight && 'bg-brand-gradient text-white',
              )}
            >
              <dt className={cn(r.highlight ? 'font-semibold' : 'text-muted')}>{r.label}</dt>
              <dd
                className={cn(
                  'text-right tabular-nums',
                  r.highlight ? 'text-xl font-bold' : 'font-medium',
                )}
              >
                {r.value}
              </dd>
            </div>
          ))}
        </dl>
      </section>

      {error && (
        <div className="mt-4">
          <Notice tone="danger">{error}</Notice>
        </div>
      )}
    </StepCard>
  )
}
