import { LoaderCircle } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { AdSlot } from './ad-slot'
import { BankBadge } from './bank-badge'
import { CancelApplication } from './cancel-application'
import { StepCard } from './step-ui'
import { type StepProps } from './step-props'
import { useElapsed } from './timers'

/** The bank is deciding (BANK_REVIEW) or booking the loan (BOOKING). The screen refreshes itself. */
export function WaitStep(props: StepProps) {
  const { app, reload } = props
  const slow = useElapsed(20_000, app.stage)
  const booking = app.stage === 'BOOKING'
  // Fills the rest of the screen (top bar, page padding and title band take ~12.5rem), so the
  // page doesn't scroll; on very short screens it stops at 30rem and scrolls instead
  return (
    <div className="flex h-[calc(100dvh-12.5rem)] min-h-[30rem] flex-col gap-4">
      <StepCard narrow className="flex max-w-none flex-[3] flex-col justify-center border-0">
        <div className="flex flex-col items-center gap-4 py-4">
          <BankBadge bank={app.bank} className="h-16 w-44 border border-border px-3 py-2" />
          <LoaderCircle
            className="size-12 animate-spin text-primary"
            role="status"
            aria-label="Waiting"
          />
          <h2 className="text-2xl font-semibold">
            {booking
              ? `Confirming the Down Payment with ${app.bank.name}`
              : `Sending the Application to ${app.bank.name}`}
          </h2>
          <p className="text-sm text-muted">
            This usually takes a few seconds. Please keep this page open.
          </p>
          {slow && (
            <>
              <p className="text-sm text-muted">
                The bank is taking longer than usual. This page updates by itself, and the platform
                keeps checking with the bank.
              </p>
              <div className="flex flex-wrap justify-center gap-2">
                <Button variant="outline" size="sm" onClick={() => void reload()}>
                  Refresh status
                </Button>
                {!booking && <CancelApplication {...props} />}
              </div>
            </>
          )}
        </div>
      </StepCard>
      <AdSlot className="mx-auto w-full flex-1 border-0 sm:w-3/4" />
    </div>
  )
}
