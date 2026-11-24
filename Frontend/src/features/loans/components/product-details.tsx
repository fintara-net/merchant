import { BadgeCheck, Smartphone } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Input, Label } from '@/components/ui/input'
import { IMEI_PATTERN, verifyImei } from '../api'
import { rs, approxRs } from '../format'
import type { Application } from '../types'
import { BankBadge } from './bank-badge'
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

  const rows: { label: string; value: ReactNode }[] = [
    { label: 'Minimum down payment', value: rs(plan.downPaymentPaisa) },
    { label: 'Loan amount', value: rs(plan.loanPaisa) },
    { label: 'Installments', value: `${plan.tenure} × ${approxRs(plan.emiPaisa)}` },
    {
      label: 'Bank',
      value: (
        // The logo only; the name stays for screen readers and as a tooltip
        <span className="inline-flex" title={app.bank.name}>
          <BankBadge bank={app.bank} className="h-11 w-28 border border-border px-2 py-1" />
          <span className="sr-only">{app.bank.name}</span>
        </span>
      ),
    },
  ]

  return (
    <section className="mb-6">
      <NumberedHeading n={4}>Product details</NumberedHeading>
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,26rem)]">
        <div className="flex min-w-0 flex-col gap-4">
          {/* The product on one line, as on the new application page */}
          <div className="flex items-center gap-4 rounded-md bg-surface-sunken p-4">
            <span className="grid size-11 shrink-0 place-items-center rounded-md bg-brand-gradient text-white">
              <Smartphone className="size-5" aria-hidden />
            </span>
            <p className="min-w-0 flex-1 truncate font-semibold">{app.product.name}</p>
            <div className="text-right">
              <p className="text-sm text-muted">MRP</p>
              <p className="font-semibold tabular-nums">{rs(plan.mrpPaisa)}</p>
            </div>
          </div>

          <div>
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
              className={
                error ? 'mt-1.5 text-sm font-medium text-danger' : 'mt-1.5 text-sm text-muted'
              }
            >
              {error ??
                (imei.verified
                  ? 'The IMEI number is verified.'
                  : 'Verify the handset’s IMEI number before choosing the down payment.')}
            </p>
          </div>
        </div>

        {/* The loan, in a box on the right */}
        <dl className="divide-y divide-rule rounded-lg border border-border text-base">
          {rows.map((r) => (
            <div key={r.label} className="flex items-center justify-between gap-4 px-5 py-3.5">
              <dt className="text-muted">{r.label}</dt>
              <dd className="text-right font-medium tabular-nums">{r.value}</dd>
            </div>
          ))}
        </dl>
      </div>
    </section>
  )
}
