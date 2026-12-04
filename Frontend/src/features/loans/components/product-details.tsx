import { useQuery } from '@tanstack/react-query'
import { BadgeCheck, ShieldOff, Undo2 } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Input, Label } from '@/components/ui/input'
import { catalogQueryOptions, IMEI_PATTERN, verifyImei } from '../api'
import { rs } from '../format'
import type { Application, DeviceLabel } from '../types'
import { NumberedHeading } from './step-ui'

/**
 * The item's IMEI or serial number, as the store has typed it, and whether it has been verified.
 * `enabled`: the store ticked the box to record it. It's optional; once ticked, it must be
 * verified before the down payment.
 */
export interface ImeiState {
  value: string
  verified: boolean
  enabled?: boolean
  /** Which one it is (set once the box is ticked), so other parts of the page can say so */
  label?: DeviceLabel
  /** The store chose to sell without the IMEI and agreed to pay the commission directly */
  waived?: boolean
}

/** A serial number from the product label: 6–20 letters, digits or dashes (as in the demo) */
const SERIAL_PATTERN = /^[A-Za-z0-9-]{6,20}$/

/** Checks a serial number the way the demo does: the format only, after a short wait */
async function verifySerial(serial: string): Promise<{ valid: boolean; message?: string }> {
  await new Promise((resolve) => setTimeout(resolve, 600))
  return SERIAL_PATTERN.test(serial)
    ? { valid: true }
    : { valid: false, message: 'Enter the serial number from the product label.' }
}

/**
 * The product being financed and, when the store ticks the box, its IMEI (phones) or serial
 * number (everything else) with a Verify button. Changing it after verifying asks for a new check.
 */
export function ProductDetails({
  app,
  imei,
  onImeiChange,
  onSkipImei,
}: {
  app: Application
  imei: ImeiState
  onImeiChange: (next: ImeiState) => void
  /** Asks the store to agree to sell without the IMEI */
  onSkipImei?: () => void
}) {
  const [checking, setChecking] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const { plan } = app
  // IMEI or serial number, as the product's category says
  const { data: catalog } = useQuery(catalogQueryOptions)
  const details = catalog?.products.find((p) => p.id === app.product.id)
  const label: DeviceLabel = app.product.deviceLabel ?? details?.deviceLabel ?? 'IMEI Number'
  const isImei = label === 'IMEI Number'
  const what = isImei ? 'IMEI number' : 'serial number'
  // A phone's IMEI is required; a serial number is optional, behind a checkbox
  const enabled = isImei || imei.enabled === true
  const complete = isImei ? IMEI_PATTERN.test(imei.value) : imei.value.trim().length > 0

  const verify = async () => {
    if (!complete || checking) return
    setChecking(true)
    setError(null)
    try {
      const result = isImei ? await verifyImei(imei.value) : await verifySerial(imei.value.trim())
      if (result.valid)
        onImeiChange({ value: imei.value.trim(), verified: true, enabled: true, label })
      else setError(result.message ?? `This ${what} couldn’t be verified. Check it and try again.`)
    } catch {
      setError(`The ${what} couldn’t be checked. Try again.`)
    } finally {
      setChecking(false)
    }
  }

  return (
    <section className="mb-6">
      <NumberedHeading n={4}>Product Details</NumberedHeading>
      {/* Half and half: the product on the left, its IMEI or serial number on the right */}
      <div className="grid items-start gap-4 md:grid-cols-2">
        {/* The product as on the new application page: name, model, MRP and key specs */}
        <div className="flex flex-col gap-2.5 rounded-md bg-surface-sunken p-4">
          <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-1">
            <div className="min-w-0 flex-[1_1_12rem]">
              <p className="font-semibold">{app.product.name}</p>
              {details?.model && <p className="text-xs text-muted">Model {details.model}</p>}
            </div>
            <div className="flex items-baseline gap-1.5 sm:block sm:text-right">
              <p className="text-xs text-muted">MRP</p>
              <p className="font-semibold tabular-nums">{rs(plan.mrpPaisa)}</p>
            </div>
          </div>
          {details?.specs && details.specs.length > 0 && (
            <ul aria-label="Key specs" className="flex flex-wrap gap-1.5">
              {details.specs.map((spec) => (
                <li
                  key={spec}
                  className="rounded-sm border border-border bg-surface px-2 py-0.5 text-xs"
                >
                  {spec}
                </li>
              ))}
            </ul>
          )}
        </div>

        <div className="flex min-w-0 flex-col gap-4">
          {isImei ? (
            <p className="text-sm text-muted">
              Required. Verify the handset&apos;s IMEI number before the down payment.
            </p>
          ) : (
            <label className="flex cursor-pointer items-start gap-3">
              <Checkbox
                className="mt-0.5"
                checked={enabled}
                onChange={(e) => {
                  setError(null)
                  // Unticking drops what was typed: nothing is recorded
                  onImeiChange({ value: '', verified: false, enabled: e.target.checked, label })
                }}
              />
              <span>
                <span className="block text-sm font-semibold">Enter the {label}</span>
                <span className="block text-sm text-muted">
                  Optional. Once ticked, the {what} must be verified before the down payment.
                </span>
              </span>
            </label>
          )}

          {imei.waived && (
            <div className="flex items-start gap-3 rounded-lg border border-warning/40 bg-warning-soft p-4">
              <span className="grid size-9 shrink-0 place-items-center rounded-full bg-surface text-warning">
                <ShieldOff aria-hidden className="size-4" />
              </span>
              <div className="min-w-0 flex-1">
                <p className="text-sm font-semibold text-warning">Selling without the IMEI</p>
                <p className="mt-0.5 text-sm text-muted">
                  {app.store.name} pays Fintara&apos;s commission for this loan directly.
                </p>
                <Button
                  size="sm"
                  className="mt-3"
                  onClick={() => onImeiChange({ value: '', verified: false, enabled: true, label })}
                >
                  <Undo2 aria-hidden />
                  Enter the IMEI instead
                </Button>
              </div>
            </div>
          )}

          {enabled && !imei.waived && (
            <div>
              <Label htmlFor="imei">{label}</Label>
              <div className="mt-1.5 flex gap-2">
                <Input
                  id="imei"
                  value={imei.value}
                  readOnly={imei.verified}
                  inputMode={isImei ? 'numeric' : 'text'}
                  maxLength={isImei ? 15 : 20}
                  autoComplete="off"
                  // Straight in when the store has just ticked the box (not for the required IMEI)
                  autoFocus={!isImei}
                  placeholder={
                    isImei ? '15 digits, dial *#06# on the phone' : 'From the label on the product'
                  }
                  aria-invalid={error ? true : undefined}
                  aria-describedby="imei-help"
                  onChange={(e) => {
                    setError(null)
                    const value = isImei
                      ? e.target.value.replace(/\D/g, '')
                      : e.target.value.replace(/[^A-Za-z0-9-]/g, '').toUpperCase()
                    onImeiChange({ value, verified: false, enabled: true, label })
                  }}
                  onKeyDown={(e) => e.key === 'Enter' && !imei.verified && void verify()}
                />
                {imei.verified ? (
                  <>
                    <span className="inline-flex h-9 shrink-0 items-center gap-1.5 rounded-lg bg-success px-3 text-sm font-semibold text-white">
                      <BadgeCheck aria-hidden className="size-4" />
                      Verified
                    </span>
                    <Button
                      variant="ghost"
                      className="shrink-0"
                      onClick={() =>
                        onImeiChange({ value: imei.value, verified: false, enabled: true, label })
                      }
                    >
                      Change
                    </Button>
                  </>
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
                role={error ? 'alert' : undefined}
                className={
                  error ? 'mt-1.5 text-sm font-medium text-danger' : 'mt-1.5 text-sm text-muted'
                }
              >
                {error ??
                  (imei.verified
                    ? `The ${what} is verified.`
                    : `Verify the ${what} to unlock the payment mode.`)}
              </p>
              {isImei && !imei.verified && onSkipImei && (
                <>
                  <div className="my-3 flex items-center gap-3 text-xs text-muted">
                    <span className="h-px flex-1 bg-border" />
                    or
                    <span className="h-px flex-1 bg-border" />
                  </div>
                  <Button
                    variant="outline"
                    onClick={onSkipImei}
                    className="w-full border-transparent bg-highlight text-highlight-ink hover:border-transparent hover:bg-highlight hover:brightness-95 active:bg-highlight active:brightness-90"
                  >
                    <ShieldOff aria-hidden />
                    Continue without IMEI
                  </Button>
                  <p className="mt-1.5 text-center text-xs text-muted">
                    The store pays Fintara&apos;s commission directly.
                  </p>
                </>
              )}
            </div>
          )}
        </div>
      </div>
    </section>
  )
}
