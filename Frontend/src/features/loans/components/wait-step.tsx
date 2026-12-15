import { type ReactNode } from 'react'
import { LoaderCircle } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { AdSlot } from './ad-slot'
import { BankBadge } from './bank-badge'
import { CancelApplication } from './cancel-application'
import { Notice, StepCard } from './step-ui'
import { type StepProps } from './step-props'
import { useElapsed } from './timers'

/**
 * The bank is booking the loan (BOOKING). An application still "with the bank" (BANK_REVIEW) was
 * started before the bank connection: the bank now answers with the code, so it can't move on.
 */
export function WaitStep(props: StepProps) {
  const { app, reload } = props
  const slow = useElapsed(20_000, app.stage)
  const booking = app.stage === 'BOOKING'
  if (!booking) {
    return (
      <StepCard
        narrow
        footer={
          <>
            <span className="flex-1" />
            <CancelApplication {...props} />
          </>
        }
      >
        <BankBadge bank={app.bank} className="h-16 w-44 border border-border px-3 py-2" />
        <Notice tone="warning">
          This application was started before the bank connection, so the bank can’t answer it.
          Cancel it and start a new application.
        </Notice>
      </StepCard>
    )
  }
  return (
    <BankWaiting bank={app.bank} title={`Confirming the Down Payment with ${app.bank.name}`}>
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
          </div>
        </>
      )}
    </BankWaiting>
  )
}

/** The full-screen wait while the bank answers */
export function BankWaiting({
  bank,
  title,
  children,
}: {
  bank: { code: string; name: string }
  title: string
  children?: ReactNode
}) {
  // Fills the rest of the screen (top bar, page padding and title band take ~12.5rem), so the
  // page doesn't scroll; on very short screens it stops at 30rem and scrolls instead
  return (
    <div className="flex h-[calc(100dvh-12.5rem)] min-h-[30rem] flex-col gap-4">
      <StepCard narrow className="flex max-w-none flex-[3] flex-col justify-center border-0">
        <div className="flex flex-col items-center gap-4 py-4">
          <BankBadge bank={bank} className="h-16 w-44 border border-border px-3 py-2" />
          <LoaderCircle
            className="size-12 animate-spin text-primary"
            role="status"
            aria-label="Waiting"
          />
          <h2 className="text-2xl font-semibold">{title}</h2>
          <p className="text-sm text-muted">
            This usually takes a few seconds. Please keep this page open.
          </p>
          {children}
        </div>
      </StepCard>
      <AdSlot className="mx-auto w-full flex-1 border-0 sm:w-3/4" />
    </div>
  )
}
