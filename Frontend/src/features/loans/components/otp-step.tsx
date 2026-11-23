import { useNavigate } from '@tanstack/react-router'
import { ShieldCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { loansApi } from '../api'
import { applicationDraft } from '../draft'
import { mmss } from '../format'
import { AuthorizationNote } from './authorization-note'
import { CodeInput } from './code-input'
import { Notice, StepCard, StepIcon } from './step-ui'
import { errorMessage, type StepProps } from './step-props'
import { useServerNow } from './timers'

/** The customer reads out the code the bank sent. Reading it out is also their consent. */
export function OtpStep({ app, run, reload }: StepProps) {
  const navigate = useNavigate()
  const otp = app.otp
  const length = otp?.length ?? 6
  const [digits, setDigits] = useState<string[]>(() => Array.from({ length }, () => ''))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const now = useServerNow(app.serverTime)

  const code = digits.join('')
  const complete = digits.every((d) => d !== '')
  const resendIn = otp
    ? Math.max(0, Math.ceil((Date.parse(otp.resendAvailableAt) - now) / 1000))
    : 0

  const clear = () => setDigits(Array.from({ length }, () => ''))

  const verify = async () => {
    if (!complete || busy) return
    setBusy(true)
    setError(null)
    try {
      await run(() => loansApi.verifyOtp(app.id, code))
    } catch (err) {
      setError(errorMessage(err))
      clear()
      void reload()
    } finally {
      setBusy(false)
    }
  }

  const resend = async () => {
    setBusy(true)
    setError(null)
    try {
      await run(() => loansApi.resendOtp(app.id))
      clear()
    } catch (err) {
      setError(errorMessage(err))
      void reload()
    } finally {
      setBusy(false)
    }
  }

  const editDetails = async () => {
    setBusy(true)
    try {
      await run(() => loansApi.cancel(app.id, 'EDITED_BY_STORE'))
    } catch {
      // Already closed: nothing to cancel
    }
    applicationDraft.restore()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  return (
    <StepCard narrow>
      <StepIcon>
        <ShieldCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">Enter verification code</h2>
      {otp?.demoCode && (
        <span className="rounded-sm bg-warning-soft px-2 py-1 text-xs font-semibold text-warning">
          Demo bank: the code is {otp.demoCode}
        </span>
      )}

      <CodeInput
        digits={digits}
        onChange={(next) => {
          setDigits(next)
          setError(null)
        }}
        onEnter={() => void verify()}
        disabled={busy}
      />
      {error && <Notice tone="danger">{error}</Notice>}

      <Button onClick={() => void verify()} disabled={!complete} loading={busy}>
        Submit and verify
      </Button>
      <div className="flex flex-wrap items-center justify-center gap-x-5 gap-y-2 text-sm">
        {otp && otp.resendsLeft > 0 ? (
          <button
            type="button"
            className="font-medium text-primary underline-offset-4 hover:underline disabled:text-muted disabled:no-underline"
            onClick={() => void resend()}
            disabled={resendIn > 0 || busy}
          >
            {resendIn > 0 ? `Resend code in ${mmss(resendIn)}` : 'Resend code'}
          </button>
        ) : (
          <span className="text-muted">The code can’t be sent again.</span>
        )}
        <button
          type="button"
          className="font-medium text-primary underline-offset-4 hover:underline"
          onClick={() => void editDetails()}
          disabled={busy}
        >
          Edit details
        </button>
      </div>
      <AuthorizationNote
        customerName={app.customer.accountName}
        fallbackMerchant={app.store.name}
      />
    </StepCard>
  )
}
