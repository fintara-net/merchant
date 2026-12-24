import { QRCodeSVG } from 'qrcode.react'
import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { sessionQueryOptions } from '@/features/auth/api'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { LOAN_STEPS, loansApi } from '../api'
import { mmss, rs } from '../format'
import { CancelApplication } from './cancel-application'
import { Notice, StepCard } from './step-ui'
import { errorMessage, type StepProps } from './step-props'
import { useServerNow } from './timers'

/**
 * The customer scans the bank's QR and pays from their own account, which also proves the
 * account is theirs. The screen asks the bank every few seconds; "Check payment" asks now.
 */
export function QrStep(props: StepProps) {
  const { app, run, reload } = props
  const qr = app.qr
  // The merchant signed in; the super admin has none, so the application's store is used
  const { data: user } = useQuery(sessionQueryOptions)
  const merchantCode = user?.organisation?.code || app.store.code
  const dp = app.downPayment
  const vcc = app.paymentMethod === 'VCC'
  const now = useServerNow(app.serverTime)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const secondsLeft = qr ? Math.max(0, Math.round((Date.parse(qr.expiresAt) - now) / 1000)) : 0
  const open = qr !== null && (qr.status === 'WAITING' || qr.status === 'SCANNED')
  const live = open && secondsLeft > 0
  const paid = qr?.status === 'PAID'
  const expired = qr !== null && (qr.status === 'EXPIRED' || (open && secondsLeft <= 0))
  const unusable = qr !== null && (qr.status === 'FAILED' || qr.status === 'CANCELLED')
  const needsNewQr = qr === null || expired || unusable

  const status: { text: string; tone: 'ok' | 'bad' | 'wait' } | null = !qr
    ? null
    : paid
      ? { text: 'Payment received', tone: 'ok' }
      : expired
        ? { text: 'QR expired', tone: 'bad' }
        : unusable
          ? { text: 'Payment not accepted', tone: 'bad' }
          : qr.status === 'SCANNED'
            ? { text: 'QR scanned. Waiting for confirmation in the app', tone: 'wait' }
            : { text: 'Waiting for payment', tone: 'wait' }

  const act = async (call: () => Promise<unknown>) => {
    setBusy(true)
    setError(null)
    try {
      await call()
    } catch (err) {
      setError(errorMessage(err))
      void reload()
    } finally {
      setBusy(false)
    }
  }
  const createQr = () => act(() => run(() => loansApi.newQr(app.id)))
  const change = () => act(() => run(() => loansApi.changeDownPayment(app.id)))
  const checkPayment = () => act(() => run(() => loansApi.checkPayment(app.id)))

  const next = LOAN_STEPS.newQr ? 'Create a new QR.' : 'Cancel and start again.'
  const overlay = !qr
    ? `The QR couldn’t be created. ${next}`
    : unusable
      ? `This QR can’t be used any more. ${next}`
      : `This QR has expired. ${next}`

  return (
    <StepCard
      footer={
        <>
          {!paid && LOAN_STEPS.changeDownPayment && (
            <Button variant="outline" size="sm" onClick={() => void change()} disabled={busy}>
              Change option
            </Button>
          )}
          {!paid && <CancelApplication {...props} />}
          <span className="flex-1" />
          {needsNewQr && LOAN_STEPS.newQr && (
            <Button onClick={() => void createQr()} loading={busy}>
              Create new QR
            </Button>
          )}
          {!paid && !needsNewQr && (
            <Button onClick={() => void checkPayment()} loading={busy}>
              Check payment
            </Button>
          )}
        </>
      }
    >
      <div className="flex flex-col gap-6 md:flex-row">
        <div className="flex w-full shrink-0 flex-col items-center gap-3 md:w-64">
          <div className="relative grid w-full place-items-center rounded-md border border-border bg-surface p-4">
            {qr ? (
              <QRCodeSVG
                value={qr.payload}
                size={200}
                marginSize={0}
                title={`Payment QR for ${rs(qr.amountPaisa)}`}
                className={cn(needsNewQr && 'opacity-15')}
              />
            ) : (
              <div className="grid size-[200px] place-items-center text-sm text-muted">
                No QR to show
              </div>
            )}
            <p className="mt-2 text-xs text-muted">
              {vcc ? 'Scan to pay by Fonepay VCC' : `Scan with the ${app.bank.name} app`}
            </p>
            {needsNewQr && (
              <p className="absolute inset-x-4 top-1/2 -translate-y-1/2 rounded-md bg-surface/95 px-3 py-2 text-center text-sm font-medium shadow-sm">
                {overlay}
              </p>
            )}
          </div>
          <div
            aria-live="polite"
            className={cn(
              'flex w-full items-center justify-between rounded-md px-3 py-2 text-sm',
              paid
                ? 'bg-success-soft text-success'
                : needsNewQr
                  ? 'bg-danger-soft text-danger'
                  : live && secondsLeft <= 60
                    ? 'bg-warning-soft text-warning'
                    : 'bg-brand-gradient text-white',
            )}
          >
            <span>{live ? 'QR expires in' : paid ? 'Payment received' : 'QR expired'}</span>
            <span className="font-semibold tabular-nums">
              {live ? mmss(secondsLeft) : paid ? 'Paid' : '00:00'}
            </span>
          </div>
        </div>

        <div className="flex min-w-0 flex-1 flex-col gap-3">
          <h2 className="text-xl font-semibold">
            {vcc
              ? 'Scan to Pay the Down Payment by Fonepay VCC'
              : dp?.mode === 'CASH'
                ? 'Scan to Verify the Account'
                : 'Scan to Pay Your Down Payment'}
          </h2>
          {vcc && qr && (
            <>
              <p>
                Please pay <span className="font-semibold">{rs(qr.amountPaisa)}</span> from the
                customer&apos;s Fonepay VCC.
              </p>
              <p className="text-sm text-muted">
                This is the down payment. The Fonepay VCC then pays {rs(app.plan.emiPaisa)} a month
                for {app.plan.tenure} months, through {app.bank.name}.
              </p>
            </>
          )}
          {dp && !vcc && (
            <>
              <p>
                Please pay <span className="font-semibold">{rs(dp.qrPaisa)}</span> from the{' '}
                {app.bank.name} mobile app.
              </p>
              <p className="text-sm text-muted">
                {dp.mode === 'QR'
                  ? 'This is the full down payment.'
                  : dp.mode === 'CASH'
                    ? `This verifies the customer’s account. The down payment of ${rs(dp.cashPaisa)} is paid in cash.`
                    : `The other ${rs(dp.cashPaisa)} is paid in cash at the counter.`}
              </p>
            </>
          )}
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
            <dt className="text-muted">Pay From</dt>
            <dd>
              {vcc ? 'The customer’s Fonepay VCC' : `Account ${app.customer.accountNoMasked} only`}
            </dd>
            <dt className="text-muted">{vcc ? 'Application No.' : 'Pre-Approval No.'}</dt>
            <dd className="font-semibold">{app.offer?.preApprovalNo ?? app.reference}</dd>
            <dt className="text-muted">Narrative</dt>
            <dd>OneBNPL / {merchantCode}</dd>
          </dl>
          {status && (
            <p
              role="status"
              className={cn(
                'inline-flex items-center gap-2 self-start rounded-full px-3 py-1 text-sm font-medium',
                status.tone === 'ok' && 'bg-success-soft text-success',
                status.tone === 'bad' && 'bg-danger-soft text-danger',
                status.tone === 'wait' && 'bg-primary text-primary-foreground',
              )}
            >
              {live && (
                <span aria-hidden className="size-2 animate-pulse rounded-full bg-current" />
              )}
              {status.text}
            </p>
          )}
          {unusable && qr?.failureText && <Notice tone="warning">{qr.failureText}</Notice>}
          {error && <Notice tone="danger">{error}</Notice>}
        </div>
      </div>
    </StepCard>
  )
}
