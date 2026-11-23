import { CircleCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Input, Label } from '@/components/ui/input'
import { Table, TBody, Td } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { loansApi } from '../api'
import { rs, rupeesToPaisa } from '../format'
import type { DownPaymentMode } from '../types'
import { CancelApplication } from './cancel-application'
import { ProductDetails, type ImeiState } from './product-details'
import { Notice, NumberedHeading, StepCard } from './step-ui'
import { errorMessage, type StepProps } from './step-props'

/** The bank approved: choose how the down payment is paid. Every option includes a QR payment. */
export function DownPaymentStep(props: StepProps) {
  const { app, run, reload } = props
  const dp = app.plan.downPaymentPaisa
  const { minQrPaisa, verifyPaisa } = app.rules
  const maxCash = dp - minQrPaisa
  const splitAvailable = maxCash >= 100
  const bankName = app.bank.name
  const eligible = app.offer?.eligibleLoanPaisa
  const partial = eligible != null && eligible < app.plan.loanPaisa

  const [mode, setMode] = useState<DownPaymentMode | null>(null)
  const [cashText, setCashText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [imei, setImei] = useState<ImeiState>({ value: '', verified: false })

  const cash = rupeesToPaisa(cashText)
  const cashEntered = cashText.trim() !== ''
  let splitError: string | null = null
  if (mode === 'CASH_AND_QR' && cashEntered) {
    if (Number.isNaN(cash)) splitError = 'Enter the amount in rupees, for example 2500 or 2500.50.'
    else if (cash < 100) {
      splitError =
        'Enter at least Rs. 1.00. To pay everything by mobile banking, choose Mobile banking (QR).'
    } else if (cash > maxCash) {
      splitError = `Cash can be at most ${rs(maxCash)}, so that at least ${rs(minQrPaisa)} is paid from the mobile app.`
    }
  }
  const amounts =
    mode === 'QR'
      ? { cash: 0, qr: dp }
      : mode === 'CASH'
        ? { cash: dp - verifyPaisa, qr: verifyPaisa }
        : mode === 'CASH_AND_QR' && cashEntered && !splitError
          ? { cash, qr: dp - cash }
          : null

  const submit = async () => {
    if (!mode || !amounts || !imei.verified) return
    setBusy(true)
    setError(null)
    try {
      await run(() =>
        loansApi.chooseDownPayment(app.id, mode, mode === 'CASH_AND_QR' ? amounts.cash : undefined),
      )
    } catch (err) {
      setError(errorMessage(err))
      setBusy(false)
      void reload()
    }
  }

  const options: { value: DownPaymentMode; title: string; description: string; off?: boolean }[] = [
    {
      value: 'QR',
      title: 'Mobile banking (QR)',
      description: `Pay the full down payment of ${rs(dp)} from the ${bankName} mobile app.`,
    },
    {
      value: 'CASH_AND_QR',
      title: 'Cash + mobile banking',
      description: splitAvailable
        ? 'Pay part in cash at the counter and the balance from the mobile app.'
        : `Not available: the down payment must be above ${rs(minQrPaisa + 100)}.`,
      off: !splitAvailable,
    },
    {
      value: 'CASH',
      title: 'Cash',
      description: `Pay in cash at the counter. ${rs(verifyPaisa)} is paid from the mobile app to verify the account.`,
    },
  ]

  const note: Record<DownPaymentMode, string> = {
    QR: `After you submit, a QR is shown. The customer scans it with the ${bankName} mobile app to pay.`,
    CASH_AND_QR:
      'After you submit, a QR is shown for the mobile banking amount. Cash is collected after the QR payment is received.',
    CASH: `The ${rs(verifyPaisa)} is part of the down payment, not an extra charge. It confirms the account belongs to the customer. Cash is collected after it’s received.`,
  }

  return (
    <StepCard
      footer={
        <>
          <CancelApplication {...props} />
          <span className="flex-1 text-right text-sm text-muted">
            {!imei.verified && 'Verify the IMEI number to continue.'}
          </span>
          <Button
            disabled={!amounts || !imei.verified}
            loading={busy}
            onClick={() => void submit()}
          >
            {busy ? 'Creating QR…' : 'Submit'}
          </Button>
        </>
      }
    >
      <ProductDetails app={app} imei={imei} onImeiChange={setImei} />

      <div className="mb-6 flex items-start gap-3 rounded-md bg-success-soft px-4 py-3 text-sm">
        <CircleCheck className="mt-0.5 size-5 shrink-0 text-success" aria-hidden />
        <div>
          <p className="font-semibold text-success">
            {partial
              ? `You’re eligible for a loan of ${rs(eligible)} from ${bankName}.`
              : `Congratulations! You’re eligible for the loan from ${bankName}.`}
          </p>
          <p className="text-foreground">
            Please choose one of the options below to pay the down payment of {rs(dp)}.
          </p>
        </div>
      </div>

      <NumberedHeading n={5}>Down payment options</NumberedHeading>
      <div
        className="grid gap-3 md:grid-cols-3"
        role="radiogroup"
        aria-label="Down payment options"
      >
        {options.map((o) => (
          <label
            key={o.value}
            className={cn(
              'flex cursor-pointer flex-col gap-1 rounded-md border p-4 transition-colors',
              mode === o.value
                ? 'border-primary bg-surface ring-1 ring-primary'
                : 'border-border hover:border-primary/60',
              o.off && 'cursor-not-allowed opacity-60 hover:border-border hover:bg-transparent',
            )}
          >
            <span className="flex items-center gap-2">
              <input
                type="radio"
                name="mode"
                value={o.value}
                checked={mode === o.value}
                disabled={o.off || busy}
                onChange={() => {
                  setMode(o.value)
                  setError(null)
                }}
                className="accent-primary"
              />
              <span className="text-sm font-semibold">{o.title}</span>
            </span>
            <span className="text-sm text-muted">{o.description}</span>
          </label>
        ))}
      </div>

      {mode && (
        <div className="mt-5 flex flex-col gap-3">
          {mode === 'CASH_AND_QR' && (
            <div className="flex max-w-xs flex-col gap-1.5">
              <Label htmlFor="split-cash">Amount to pay in cash (Rs.)</Label>
              <Input
                id="split-cash"
                inputMode="decimal"
                placeholder="Enter amount"
                autoComplete="off"
                autoFocus
                value={cashText}
                aria-invalid={splitError ? true : undefined}
                onChange={(e) => setCashText(e.target.value)}
              />
              <p className="text-xs text-muted">
                Up to {rs(maxCash)}. At least {rs(minQrPaisa)} is paid from the mobile app.
              </p>
            </div>
          )}
          {splitError && <p className="text-sm font-medium text-danger">{splitError}</p>}
          <div className="max-w-md overflow-hidden rounded-md border border-border">
            <Table>
              <TBody>
                {mode !== 'QR' && (
                  <tr>
                    <Td>Cash at the counter</Td>
                    <Td className="text-right tabular-nums">{amounts ? rs(amounts.cash) : '–'}</Td>
                  </tr>
                )}
                <tr>
                  <Td>
                    {mode === 'CASH'
                      ? 'Mobile banking (account verification)'
                      : 'Mobile banking (QR)'}
                  </Td>
                  <Td className="text-right tabular-nums">{amounts ? rs(amounts.qr) : '–'}</Td>
                </tr>
                <tr>
                  <Td className="font-semibold">Total down payment</Td>
                  <Td className="text-right font-semibold tabular-nums">{rs(dp)}</Td>
                </tr>
              </TBody>
            </Table>
          </div>
          <p className="text-sm text-muted">{note[mode]}</p>
        </div>
      )}
      {error && (
        <div className="mt-4">
          <Notice tone="danger">{error}</Notice>
        </div>
      )}
    </StepCard>
  )
}
