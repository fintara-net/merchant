import { BadgeCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Input, Label } from '@/components/ui/input'
import { IMEI_PATTERN, verifyImei } from '../api'
import { rs } from '../format'
import type { Application } from '../types'
import { NumberedHeading } from './step-ui'

/** What the store has typed for the handset, and whether it has been verified */
export interface ImeiState {
  value: string
  verified: boolean
}

/**
 * The product being financed, and the handset's IMEI with a Verify button. The down payment can
 * only go ahead once the IMEI is verified; changing it after that asks for a new check.
 */
export function ProductDetails({
  app,
  imei,
  onImeiChange,
}: {
  app: Application
  imei: ImeiState
  onImeiChange: (next: ImeiState) => void
}) {
  const [checking, setChecking] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const { plan } = app
  const complete = IMEI_PATTERN.test(imei.value)

  const verify = async () => {
    if (!complete || checking) return
    setChecking(true)
    setError(null)
    try {
      const result = await verifyImei(imei.value)
      if (result.valid) onImeiChange({ value: imei.value, verified: true })
      else
        setError(result.message ?? 'This IMEI number couldn’t be verified. Check it and try again.')
    } catch {
      setError('The IMEI number couldn’t be checked. Try again.')
    } finally {
      setChecking(false)
    }
  }

  const rows: { label: string; value: string }[] = [
    { label: 'Product', value: app.product.name },
    { label: 'MRP', value: rs(plan.mrpPaisa) },
    { label: 'Minimum down payment', value: rs(plan.downPaymentPaisa) },
    { label: 'Loan amount', value: rs(plan.loanPaisa) },
    { label: 'Installments', value: `${plan.tenure} × ${rs(plan.emiPaisa)}` },
    { label: 'Bank', value: app.bank.name },
  ]

  return (
    <section className="mb-6">
      <NumberedHeading n={4}>Product details</NumberedHeading>
      <dl className="grid gap-x-6 gap-y-2 rounded-lg border border-border p-4 text-sm sm:grid-cols-2">
        {rows.map((r) => (
          <div key={r.label} className="flex items-baseline justify-between gap-4 sm:block">
            <dt className="text-muted">{r.label}</dt>
            <dd className="text-right font-medium tabular-nums sm:text-left">{r.value}</dd>
          </div>
        ))}
      </dl>

      <div className="mt-4 max-w-md">
        <Label htmlFor="imei">IMEI number</Label>
        <div className="mt-1.5 flex gap-2">
          <Input
            id="imei"
            value={imei.value}
            inputMode="numeric"
            maxLength={15}
            autoComplete="off"
            placeholder="15 digits, dial *#06# on the phone"
            aria-invalid={error ? true : undefined}
            aria-describedby="imei-help"
            onChange={(e) => {
              setError(null)
              onImeiChange({ value: e.target.value.replace(/\D/g, ''), verified: false })
            }}
            onKeyDown={(e) => e.key === 'Enter' && void verify()}
          />
          {imei.verified ? (
            <span className="inline-flex h-9 shrink-0 items-center gap-1.5 rounded-lg bg-success px-3 text-sm font-semibold text-white">
              <BadgeCheck aria-hidden className="size-4" />
              Verified
            </span>
          ) : (
            <Button
              className="shrink-0"
              disabled={!complete}
              loading={checking}
              onClick={() => void verify()}
            >
              Verify
            </Button>
          )}
        </div>
        <p
          id="imei-help"
          className={error ? 'mt-1.5 text-xs font-medium text-danger' : 'mt-1.5 text-xs text-muted'}
        >
          {error ??
            (imei.verified
              ? 'The IMEI number is verified.'
              : 'Verify the handset’s IMEI number before choosing the down payment.')}
        </p>
      </div>
    </section>
  )
}
