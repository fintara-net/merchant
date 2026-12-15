import { useNavigate } from '@tanstack/react-router'
import { CircleCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { loansApi } from '../api'
import { applicationDraft } from '../draft'
import { mmss } from '../format'
import { BankBadge } from './bank-badge'
import { CodeInput } from './code-input'
import { Notice, StepCard, StepIcon } from './step-ui'
import { errorMessage, type StepProps } from './step-props'
import { useServerNow } from './timers'
import { BankWaiting } from './wait-step'

/** The customer reads out the code the bank sent. Reading it out is also their consent. */
export function OtpStep({ app, run, reload }: StepProps) {
  const navigate = useNavigate()
  const otp = app.otp
  const length = otp?.length ?? 6
  const [digits, setDigits] = useState<string[]>(() => Array.from({ length }, () => ''))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [verifying, setVerifying] = useState(false)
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
    setVerifying(true)
    setError(null)
    try {
      await run(() => loansApi.verifyOtp(app.id, code))
    } catch (err) {
      setError(errorMessage(err))
      clear()
      void reload()
    } finally {
      setBusy(false)
      setVerifying(false)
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

  // The bank's logo wherever the message names the bank; its name stays for screen readers
  const bankMark = (
    <span className="inline-flex align-middle">
      <BankBadge bank={app.bank} className="h-10 w-24 border border-border px-1.5" />
      <span className="sr-only">{app.bank.name}</span>
    </span>
  )

  if (verifying) {
    return <BankWaiting bank={app.bank} title={`Sending the Application to ${app.bank.name}`} />
  }

  // Resend and Edit on the left, Submit on the right, each in its own colour
  const footer = (
    <>
      {otp && otp.resendsLeft > 0 ? (
        <Button
          size="sm"
          variant="outline"
          onClick={() => void resend()}
          disabled={resendIn > 0 || busy}
          className="border-transparent bg-highlight text-highlight-ink hover:border-transparent hover:bg-highlight hover:brightness-95 active:bg-highlight active:brightness-90"
        >
          {resendIn > 0 ? `Resend code in ${mmss(resendIn)}` : 'Resend code'}
        </Button>
      ) : (
        <span className="text-sm text-muted">The code can’t be sent again.</span>
      )}
      <Button size="sm" variant="outline" onClick={() => void editDetails()} disabled={busy}>
        Edit details
      </Button>
      <Button className="ml-auto" onClick={() => void verify()} disabled={!complete} loading={busy}>
        Submit and verify
      </Button>
    </>
  )

  return (
    <StepCard narrow footer={footer}>
      <StepIcon tone="success">
        <CircleCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">Application Submitted Successfully</h2>
      <div className="flex w-full flex-col gap-2.5 rounded-md bg-surface-sunken p-4 text-left text-sm leading-7">
        <p>Dear {app.customer.accountName},</p>
        <p>Thank you for applying for EMI with ONEBNPL. Your application has been submitted.</p>
        <p>
          {bankMark} has sent a One-Time Password (OTP) to your registered mobile number
          {otp ? <span className="font-semibold"> {otp.sentTo}</span> : null}.
        </p>
        <p className="font-semibold">
          For your security, please enter the OTP yourself. Do not share it with anyone, including
          our store staff.
        </p>
      </div>
      <h3 className="text-base font-semibold">Enter the OTP</h3>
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
    </StepCard>
  )
}
