import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import type { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { isUnauthorized, setStepUpHandler } from '@/lib/api-client'
import { applyFormErrors, formErrorsFrom } from '@/lib/form-errors'
import { authKeys, recoveryCodeSchema, twoFactorCodeSchema } from './api'
import { RecoveryCodes } from './components/recovery-codes'
import { TwoFactorSetupSteps } from './components/two-factor-setup'
import { twoFactorKeys, verifyTwoFactor } from './two-factor'

interface StepUpProviderProps {
  /** 2FA is switched on for this server; when off the server never asks */
  enabled: boolean
  /** Shown with the recovery codes after setting 2FA up here */
  accountName: string
  /** The session ended while asking (e.g. too many wrong codes) */
  onSignedOut: () => void
  children: ReactNode
}

type Stage = 'verify' | 'setup' | { codes: string[] }

/**
 * A change (save, delete, …) needs a 2FA check from the last few minutes. When the server
 * asks for one, this shows a code prompt (or the setup steps, for users without 2FA) and the
 * API client then sends the change again. See setStepUpHandler in lib/api-client.
 */
export function StepUpProvider({
  enabled,
  accountName,
  onSignedOut,
  children,
}: StepUpProviderProps) {
  const queryClient = useQueryClient()
  const [pending, setPending] = useState<{ resolve: (ok: boolean) => void } | null>(null)
  const [stage, setStage] = useState<Stage>('verify')

  useEffect(() => {
    if (!enabled) return
    setStepUpHandler(
      ({ enrolled }) =>
        new Promise<boolean>((resolve) => {
          setStage(enrolled ? 'verify' : 'setup')
          setPending({ resolve })
        }),
    )
    return () => setStepUpHandler(null)
  }, [enabled])

  const finish = (ok: boolean) => {
    pending?.resolve(ok)
    setPending(null)
  }

  const signedOut = () => {
    finish(false)
    onSignedOut()
  }

  const setupDone = () => {
    queryClient.removeQueries({ queryKey: twoFactorKeys.setup })
    // The session now has 2FA on
    void queryClient.invalidateQueries({ queryKey: authKeys.all })
    finish(true)
  }

  const title =
    stage === 'verify'
      ? 'Confirm it’s you'
      : stage === 'setup'
        ? 'Set up two-factor authentication'
        : 'Save your recovery codes'
  const description =
    stage === 'verify'
      ? 'Changes need a code from your authenticator app every few minutes.'
      : stage === 'setup'
        ? 'Changes need a code from an authenticator app. Set one up to continue.'
        : "Two-factor authentication is on. If you lose your phone, each code signs you in once. They won't be shown again."

  return (
    <>
      {children}
      <Dialog
        open={pending !== null}
        // The recovery codes must be acknowledged, not dismissed
        onClose={() => typeof stage !== 'object' && finish(false)}
        title={title}
        description={description}
        className={stage === 'verify' ? undefined : 'max-w-xl'}
      >
        <div>
          {stage === 'verify' && (
            <VerifyForm
              onVerified={() => finish(true)}
              onCancel={() => finish(false)}
              onSignedOut={signedOut}
            />
          )}
          {stage === 'setup' && (
            <TwoFactorSetupSteps
              onEnabled={(codes) => setStage({ codes })}
              // Turned on in another tab: this sign-in still needs a code
              onAlreadyOn={() => setStage('verify')}
              onSignedOut={signedOut}
            />
          )}
          {typeof stage === 'object' && (
            <RecoveryCodes codes={stage.codes} accountName={accountName} onDone={setupDone} />
          )}
        </div>
      </Dialog>
    </>
  )
}

interface VerifyFormProps {
  onVerified: () => void
  onCancel: () => void
  onSignedOut: () => void
}

function VerifyForm(props: VerifyFormProps) {
  const [useRecoveryCode, setUseRecoveryCode] = useState(false)
  return useRecoveryCode ? (
    <RecoveryCodeForm {...props} onSwitch={() => setUseRecoveryCode(false)} />
  ) : (
    <CodeForm {...props} onSwitch={() => setUseRecoveryCode(true)} />
  )
}

type FormProps = VerifyFormProps & { onSwitch: () => void }

function CodeForm({ onVerified, onCancel, onSignedOut, onSwitch }: FormProps) {
  const form = useForm<
    z.input<typeof twoFactorCodeSchema>,
    unknown,
    z.output<typeof twoFactorCodeSchema>
  >({
    resolver: zodResolver(twoFactorCodeSchema),
    defaultValues: { code: '' },
  })
  const { errors, isSubmitting } = form.formState

  const submit = async ({ code }: z.output<typeof twoFactorCodeSchema>) => {
    try {
      await verifyTwoFactor({ code })
      onVerified()
    } catch (error) {
      if (isUnauthorized(error)) return onSignedOut()
      applyFormErrors(form.setError, formErrorsFrom(error))
      form.setValue('code', '')
      form.setFocus('code')
    }
  }

  return (
    <form noValidate className="flex flex-col gap-4" onSubmit={form.handleSubmit(submit)}>
      <Field
        id="step-up-code"
        label="Code"
        error={errors.code}
        hint="If you just used a code, wait for the next one."
      >
        <Input
          id="step-up-code"
          type="text"
          inputMode="numeric"
          autoComplete="one-time-code"
          autoFocus
          maxLength={7}
          className="h-12 max-w-48 text-center text-xl font-semibold tracking-[0.4em]"
          aria-invalid={!!errors.code}
          {...form.register('code')}
        />
      </Field>
      <FormError message={errors.root?.message} />
      <Actions
        loading={isSubmitting}
        onCancel={onCancel}
        onSwitch={onSwitch}
        switchLabel="Use a recovery code instead"
      />
    </form>
  )
}

function RecoveryCodeForm({ onVerified, onCancel, onSignedOut, onSwitch }: FormProps) {
  const form = useForm<
    z.input<typeof recoveryCodeSchema>,
    unknown,
    z.output<typeof recoveryCodeSchema>
  >({
    resolver: zodResolver(recoveryCodeSchema),
    defaultValues: { recoveryCode: '' },
  })
  const { errors, isSubmitting } = form.formState

  const submit = async ({ recoveryCode }: z.output<typeof recoveryCodeSchema>) => {
    try {
      await verifyTwoFactor({ recoveryCode })
      onVerified()
    } catch (error) {
      if (isUnauthorized(error)) return onSignedOut()
      applyFormErrors(form.setError, formErrorsFrom(error))
      form.setFocus('recoveryCode')
    }
  }

  return (
    <form noValidate className="flex flex-col gap-4" onSubmit={form.handleSubmit(submit)}>
      <Field
        id="step-up-recovery-code"
        label="Recovery code"
        error={errors.recoveryCode}
        hint="Each code works once."
      >
        <Input
          id="step-up-recovery-code"
          type="text"
          autoComplete="off"
          autoFocus
          className="font-mono"
          aria-invalid={!!errors.recoveryCode}
          {...form.register('recoveryCode')}
        />
      </Field>
      <FormError message={errors.root?.message} />
      <Actions
        loading={isSubmitting}
        onCancel={onCancel}
        onSwitch={onSwitch}
        switchLabel="Use the app instead"
      />
    </form>
  )
}

function Actions({
  loading,
  onCancel,
  onSwitch,
  switchLabel,
}: {
  loading: boolean
  onCancel: () => void
  onSwitch: () => void
  switchLabel: string
}) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <button
        type="button"
        onClick={onSwitch}
        className="text-sm font-medium text-primary underline-offset-4 hover:underline"
      >
        {switchLabel}
      </button>
      <div className="flex gap-2">
        <Button variant="outline" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={loading}>
          Verify
        </Button>
      </div>
    </div>
  )
}
