import { useQuery } from '@tanstack/react-query'
import { Info } from 'lucide-react'
import { useState } from 'react'
import { sessionQueryOptions } from '@/features/auth/api'
import { Button } from '@/components/ui/button'
import { Input, Label } from '@/components/ui/input'
import { Table, TBody, Td } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { catalogQueryOptions, loansApi } from '../api'
import { pct, rs, rupeesToPaisa } from '../format'
import type { DownPaymentMode } from '../types'
import { CancelApplication } from './cancel-application'
import { ImeiWaiverDialog } from './imei-waiver-dialog'
import { ProductDetails, type ImeiState } from './product-details'
import { ProductPanel } from './product-panel'
import { Notice, NumberedHeading, StepCard } from './step-ui'
import { errorMessage, type StepProps } from './step-props'

/**
 * The bank approved (the page's title band says so): record the item's IMEI or serial number,
 * then choose how the down payment is paid. Every option includes a QR payment. The product and
 * the loan show on the right, as on the new application page.
 */
export function DownPaymentStep(props: StepProps) {
  const { app, run, reload } = props
  const dp = app.plan.downPaymentPaisa
  const { minQrPaisa, verifyPaisa } = app.rules
  const maxCash = dp - minQrPaisa
  const splitAvailable = maxCash >= 100
  const bankName = app.bank.name
  // The product as Products describes it; just its name and MRP if it's no longer listed
  const { data: catalog } = useQuery(catalogQueryOptions)
  const product = catalog?.products.find((p) => p.id === app.product.id) ?? {
    name: app.product.name,
    mrpPaisa: app.plan.mrpPaisa,
  }

  const [mode, setMode] = useState<DownPaymentMode | null>(null)
  const [cashText, setCashText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // A phone's IMEI must be verified; a serial number is optional (the store ticks a box for it)
  const imeiRequired = (app.product.deviceLabel ?? 'IMEI Number') === 'IMEI Number'
  const [imei, setImei] = useState<ImeiState>({
    value: '',
    verified: false,
    enabled: imeiRequired,
    label: imeiRequired ? 'IMEI Number' : 'Serial Number',
  })
  // Selling without the IMEI: the store agrees to pay the commission directly (who, when, wording)
  const [waiverOpen, setWaiverOpen] = useState(false)
  const [waiverText, setWaiverText] = useState('')
  const { data: user } = useQuery(sessionQueryOptions)
  // Ticked but not verified yet: the payment options stay locked, as in the demo
  const deviceLocked =
    (imeiRequired || imei.enabled === true) && !imei.verified && imei.waived !== true
  const what = imeiRequired ? 'IMEI number' : 'serial number'
  // How to unlock the options: verify the IMEI, or verify or untick the serial number
  const unlockHint = imeiRequired ? ', or continue without it' : ', or untick the box'

  const cash = rupeesToPaisa(cashText)
  const cashEntered = cashText.trim() !== ''
  let splitError: string | null = null
  if (mode === 'CASH_AND_QR' && cashEntered) {
    if (Number.isNaN(cash)) splitError = 'Enter an amount in rupees, like 2500 or 2500.50.'
    else if (cash < 100) splitError = 'Enter at least Rs. 1.00 in cash.'
    else if (cash > maxCash)
      splitError = `Leave at least ${rs(minQrPaisa)} to pay from the mobile app.`
  }
  const splitReady = cashEntered && !splitError
  const ready = !deviceLocked && mode !== null && (mode !== 'CASH_AND_QR' || splitReady)

  const submit = async () => {
    if (!ready) return
    setBusy(true)
    setError(null)
    try {
      await run(() =>
        loansApi.chooseDownPayment(
          app.id,
          mode,
          mode === 'CASH_AND_QR' ? cash : undefined,
          // Recorded only when the store ticked the box and verified it
          (imeiRequired || imei.enabled) && imei.verified
            ? { label: imei.label ?? 'IMEI Number', value: imei.value }
            : null,
          imei.waived
            ? {
                agreedAt: new Date().toISOString(),
                agreedBy: user ? `${user.name} (${user.username})` : app.store.name,
                text: waiverText,
              }
            : null,
        ),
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
      title: 'Mobile Banking (QR)',
      description: `Pay the full down payment of ${rs(dp)} from the ${bankName} mobile app.`,
    },
    {
      value: 'CASH_AND_QR',
      title: 'Cash + Mobile Banking',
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

  // The amounts for the chosen option (null: not worked out yet)
  const amountRows: [string, number | null][] | null =
    mode === 'QR'
      ? [['Mobile Banking (QR)', dp]]
      : mode === 'CASH'
        ? [
            ['Cash at the Counter', dp - verifyPaisa],
            ['Mobile Banking (QR), to Verify the Account', verifyPaisa],
          ]
        : mode === 'CASH_AND_QR'
          ? [
              ['Cash at the Counter', splitReady ? cash : null],
              ['Mobile Banking (QR)', splitReady ? dp - cash : null],
            ]
          : null

  const footMessage = deviceLocked
    ? `Verify the ${what} to continue${unlockHint}.`
    : !mode
      ? 'Choose a down payment option to continue.'
      : mode === 'CASH_AND_QR' && !splitReady
        ? 'Enter the amount to pay in cash to continue.'
        : ''

  const discountPaisa = app.plan.discountPaisa ?? 0
  const details: [string, string][] = [
    ['MRP', rs(app.plan.mrpPaisa)],
    ...(discountPaisa > 0 ? [['Discount', rs(discountPaisa)] as [string, string]] : []),
    [`EMI Loan Amount (${pct(app.plan.financeBps)})`, rs(app.plan.loanPaisa)],
    ['Number of EMIs', String(app.plan.tenure)],
    ['EMI per Installment', rs(app.plan.emiPaisa)],
    [`Minimum Down Payment (${pct(10_000 - app.plan.financeBps)})`, rs(dp)],
  ]

  return (
    <StepCard
      footer={
        <>
          <CancelApplication {...props} size="md" />
          <span className="flex-1 text-sm text-muted">{footMessage}</span>
          <Button
            size="lg"
            className="min-w-48"
            disabled={!ready}
            loading={busy}
            onClick={() => void submit()}
          >
            {busy ? 'Creating QR…' : 'Submit'}
          </Button>
        </>
      }
    >
      <ImeiWaiverDialog
        open={waiverOpen}
        merchantName={app.store.name}
        productLocks={app.product.deviceLockEnabled ?? false}
        onClose={() => setWaiverOpen(false)}
        onAgree={(text) => {
          setWaiverText(text)
          setWaiverOpen(false)
          setImei({ value: '', verified: false, enabled: true, label: 'IMEI Number', waived: true })
        }}
      />

      {/* The IMEI and the payment on the left; the product and the loan on the right */}
      <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_21rem]">
        <div className="flex min-w-0 flex-col gap-5">
          <ProductDetails
            app={app}
            imei={imei}
            onImeiChange={setImei}
            onSkipImei={() => setWaiverOpen(true)}
          />

          <section>
            <NumberedHeading n={5}>Down Payment Options</NumberedHeading>
            {deviceLocked && (
              <p className="mb-2.5 flex items-center gap-2 rounded-md bg-warning-soft px-3 py-2 text-sm text-warning">
                <Info aria-hidden className="size-4 shrink-0" />
                {imeiRequired
                  ? `Verify the ${what} above, or continue without it, to choose an option.`
                  : `Verify the ${what} above, or untick the box, to choose an option.`}
              </p>
            )}
            <div
              className={cn('grid gap-2', deviceLocked && 'opacity-50')}
              role="radiogroup"
              aria-label="Down payment options"
            >
              {options.map((o) => {
                const off = o.off || deviceLocked || busy
                return (
                  <label
                    key={o.value}
                    className={cn(
                      'flex cursor-pointer flex-col gap-1 rounded-md border p-3 transition-colors',
                      mode === o.value
                        ? 'border-primary bg-surface ring-1 ring-primary'
                        : 'border-border hover:border-primary/60',
                      off && 'cursor-not-allowed hover:border-border',
                      o.off && 'opacity-60',
                    )}
                  >
                    <span className="flex items-center gap-2">
                      <input
                        type="radio"
                        name="mode"
                        value={o.value}
                        checked={mode === o.value}
                        disabled={off}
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
                )
              })}
            </div>

            {amountRows && !deviceLocked && (
              <div className="mt-4 flex flex-col gap-3">
                {mode === 'CASH_AND_QR' && (
                  // The label and the amount on one row; any problem shows underneath
                  <div>
                    <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
                      <Label htmlFor="cash-amount" className="whitespace-nowrap">
                        Amount to Pay in Cash (Rs.)
                      </Label>
                      <Input
                        id="cash-amount"
                        inputMode="decimal"
                        placeholder="Enter amount"
                        autoComplete="off"
                        autoFocus
                        className="w-40"
                        value={cashText}
                        aria-invalid={splitError ? true : undefined}
                        onChange={(e) => setCashText(e.target.value)}
                      />
                    </div>
                    {splitError && (
                      <p role="alert" className="mt-1.5 text-sm font-medium text-danger">
                        {splitError}
                      </p>
                    )}
                  </div>
                )}
                <div className="max-w-md overflow-hidden rounded-md border border-border">
                  <Table>
                    <TBody>
                      {amountRows.map(([label, paisa]) => (
                        <tr key={label}>
                          <Td>{label}</Td>
                          <Td className="text-right tabular-nums">
                            {paisa === null ? '–' : rs(paisa)}
                          </Td>
                        </tr>
                      ))}
                      <tr>
                        <Td className="font-semibold">Total Down Payment</Td>
                        <Td className="text-right font-semibold tabular-nums">{rs(dp)}</Td>
                      </tr>
                    </TBody>
                  </Table>
                </div>
              </div>
            )}
          </section>
        </div>

        <div className="flex min-w-0 flex-col gap-4 lg:sticky lg:top-[72px]">
          <ProductPanel product={product} compact />
          {/* The loan; the down payment to collect is highlighted */}
          <section aria-label="Payment details">
            <p className="mb-2.5 text-sm font-semibold">Payment Details</p>
            <dl className="divide-y divide-rule overflow-hidden rounded-lg border border-border text-sm">
              {details.map(([label, value], i) => {
                const highlight = i === details.length - 1
                return (
                  <div
                    key={label}
                    className={cn(
                      'flex items-baseline justify-between gap-4 px-3.5 py-1.5',
                      highlight && 'bg-highlight font-bold text-highlight-ink',
                    )}
                  >
                    <dt className={cn(!highlight && 'text-muted')}>{label}</dt>
                    <dd
                      className={cn(
                        'text-right font-medium whitespace-nowrap tabular-nums',
                        highlight && 'font-bold',
                      )}
                    >
                      {value}
                    </dd>
                  </div>
                )
              })}
            </dl>
          </section>
        </div>
      </div>

      {error && (
        <div className="mt-4">
          <Notice tone="danger">{error}</Notice>
        </div>
      )}
    </StepCard>
  )
}
