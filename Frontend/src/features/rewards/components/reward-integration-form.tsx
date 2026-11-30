import { zodResolver } from '@hookform/resolvers/zod'
import { CircleAlert, CircleCheck, Plus, Trash2 } from 'lucide-react'
import { Controller, useFieldArray, useForm, useWatch } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { Input, Label } from '@/components/ui/input'
import { Switch } from '@/components/ui/switch'
import { applyFormErrors, type FormErrors } from '@/lib/form-errors'
import {
  rewardIntegrationFormSchema,
  type RewardIntegration,
  type RewardIntegrationFormInput,
  type RewardIntegrationFormValues,
} from '../schemas'

const emptyProduct = () => ({ code: '', name: '', requiresMobileNumber: false, isActive: true })

/**
 * Super admin: which engine client a bank signs as, its engine secret, whether issuing is on, and
 * the rewards it may issue. The secret is write-only: typed here once (first set-up, or when
 * replacing it), sent to the server, and cleared from the form. The server only ever says
 * whether one is saved.
 */
export function RewardIntegrationForm({
  integration,
  onSubmit,
  onCancel,
}: {
  integration: RewardIntegration
  onSubmit: (values: RewardIntegrationFormValues) => Promise<FormErrors | void>
  onCancel: () => void
}) {
  const form = useForm<RewardIntegrationFormInput, unknown, RewardIntegrationFormValues>({
    resolver: zodResolver(rewardIntegrationFormSchema),
    defaultValues: {
      engineClientId: integration.engineClientId ?? '',
      // A first set-up always needs a secret; later saves keep the stored one unless replaced
      replaceSecret: !integration.configured,
      secret: '',
      isActive: integration.configured ? integration.isActive : true,
      products: integration.products.map((p) => ({ ...p })),
    },
  })
  const { errors, isSubmitting } = form.formState
  const rows = useFieldArray({ control: form.control, name: 'products' })
  const listError = errors.products?.root?.message ?? errors.products?.message
  const replaceSecret = useWatch({ control: form.control, name: 'replaceSecret' })
  const productRows = useWatch({ control: form.control, name: 'products' })
  // What the engine said about each saved code, the last time the set-up was saved
  const savedKind = (code: string | undefined) =>
    integration.products.find((p) => p.code === code?.trim())

  return (
    <form
      noValidate
      className="flex flex-col gap-5"
      onSubmit={form.handleSubmit(async (values) => {
        const failure = await onSubmit(values)
        // Don't keep the secret around after it was sent, whatever the outcome
        form.setValue('secret', '')
        if (failure) {
          applyFormErrors(form.setError, failure)
          if (values.replaceSecret && !failure.fields.secret) {
            form.setError('secret', { message: 'Not saved. Paste the secret again to retry.' })
          }
        }
      })}
    >
      <Field
        id="engine-client-id"
        label="Engine client ID"
        error={errors.engineClientId}
        hint="The HMAC client created for this bank in the redemption engine. Never shared between banks."
      >
        <Input
          id="engine-client-id"
          autoComplete="off"
          spellCheck={false}
          className="font-mono"
          aria-invalid={!!errors.engineClientId}
          {...form.register('engineClientId')}
        />
      </Field>

      <fieldset className="flex flex-col gap-3 rounded-md border border-border p-4">
        <legend className="px-1 text-sm font-semibold">Engine secret</legend>

        {integration.configured && <SecretStatus integration={integration} />}

        {!integration.secretStorageReady && (
          <p className="flex items-start gap-2 text-sm text-danger" role="alert">
            <CircleAlert className="mt-0.5 size-4 shrink-0" />
            This server can&apos;t save engine secrets yet: its secret encryption key isn&apos;t
            set. Ask the server administrator to set it (see the handoff), then try again.
          </p>
        )}

        {integration.configured && (
          <Controller
            control={form.control}
            name="replaceSecret"
            render={({ field }) => (
              <label className="flex items-center gap-2 text-sm">
                <Switch
                  checked={field.value}
                  disabled={!integration.secretStorageReady}
                  onCheckedChange={(on) => {
                    field.onChange(on)
                    if (!on) {
                      form.setValue('secret', '')
                      form.clearErrors('secret')
                    }
                  }}
                />
                Replace the saved secret
              </label>
            )}
          />
        )}

        {replaceSecret && (
          <Field
            id="engine-secret"
            label={integration.configured ? 'New engine secret' : 'Engine secret'}
            error={errors.secret}
            hint="Shown once by the engine when the client is created. It is stored encrypted on the server and can't be viewed again here."
          >
            <Input
              id="engine-secret"
              type="password"
              autoComplete="off"
              spellCheck={false}
              data-1p-ignore
              data-lpignore="true"
              className="font-mono"
              disabled={!integration.secretStorageReady}
              aria-invalid={!!errors.secret}
              {...form.register('secret')}
            />
          </Field>
        )}
      </fieldset>

      <Controller
        control={form.control}
        name="isActive"
        render={({ field }) => (
          <div className="flex items-center justify-between gap-4 rounded-md border border-border p-4">
            <div>
              <Label htmlFor="rewards-active">Issuing on</Label>
              <p className="mt-0.5 text-xs text-muted">
                Turn off to stop this bank issuing rewards at once. Its history stays visible.
              </p>
            </div>
            <Switch id="rewards-active" checked={field.value} onCheckedChange={field.onChange} />
          </div>
        )}
      />

      <fieldset className="flex flex-col gap-3">
        <legend className="mb-1 text-sm font-semibold">Rewards this bank may issue</legend>
        {listError && <p className="text-xs font-medium text-danger">{listError}</p>}
        {rows.fields.length === 0 && (
          <p className="text-sm text-muted">No rewards yet. Add the engine product codes below.</p>
        )}
        {rows.fields.map((row, i) => {
          const e = errors.products?.[i]
          return (
            <div key={row.id} className="flex flex-col gap-3 rounded-md border border-border p-3">
              <div className="grid gap-3 sm:grid-cols-2">
                <Field id={`product-code-${i}`} label="Engine product code" error={e?.code}>
                  <Input
                    id={`product-code-${i}`}
                    autoComplete="off"
                    spellCheck={false}
                    className="font-mono"
                    aria-invalid={!!e?.code}
                    {...form.register(`products.${i}.code`)}
                  />
                </Field>
                <Field id={`product-name-${i}`} label="Name shown to the bank" error={e?.name}>
                  <Input
                    id={`product-name-${i}`}
                    aria-invalid={!!e?.name}
                    {...form.register(`products.${i}.name`)}
                  />
                </Field>
              </div>
              <div className="flex flex-wrap items-center justify-between gap-3">
                <RewardKind saved={savedKind(productRows?.[i]?.code)} />
                <div className="flex items-center gap-3">
                  <Controller
                    control={form.control}
                    name={`products.${i}.isActive`}
                    render={({ field }) => (
                      <label className="flex items-center gap-2 text-sm">
                        <Switch checked={field.value} onCheckedChange={field.onChange} />
                        Available
                      </label>
                    )}
                  />
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label={`Remove reward ${i + 1}`}
                    onClick={() => rows.remove(i)}
                  >
                    <Trash2 />
                  </Button>
                </div>
              </div>
            </div>
          )
        })}
        <div>
          <Button variant="outline" onClick={() => rows.append(emptyProduct())}>
            <Plus /> Add reward
          </Button>
        </div>
        <p className="text-xs text-muted">
          With issuing on, each available reward is checked with the redemption engine when you
          save, using this bank&apos;s client. The engine decides whether it needs the
          customer&apos;s mobile number. Removing a reward switches it off; past issuances keep it.
        </p>
      </fieldset>

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          Save
        </Button>
      </FormActions>
    </form>
  )
}

/** Configured or not, and where the secret is kept. Never the secret. */
function SecretStatus({ integration }: { integration: RewardIntegration }) {
  if (!integration.secretAvailable) {
    return (
      <p className="flex items-start gap-2 text-sm text-danger">
        <CircleAlert className="mt-0.5 size-4 shrink-0" />
        <span>
          <strong>Not configured.</strong> The server has no usable secret for this bank, so issuing
          won&apos;t work. Replace the secret below.
        </span>
      </p>
    )
  }

  return (
    <div className="flex flex-col gap-1 text-sm">
      <p className="flex items-center gap-2 text-success">
        <CircleCheck className="size-4" /> <strong>Configured.</strong> A secret is saved for this
        bank.
      </p>
      {integration.secretSource === 'stored' && integration.secretUpdatedAt && (
        <p className="text-xs text-muted">
          Last set {new Date(integration.secretUpdatedAt).toLocaleString()}.
        </p>
      )}
      {integration.secretSource === 'configuration' && (
        <p className="text-xs text-muted">
          Kept in the server&apos;s configuration (older set-up). Replace it here to move it to the
          encrypted store; the server setting can then be removed.
        </p>
      )}
    </div>
  )
}

/** Payout or voucher, as the engine reported it on the last save. Not editable here. */
function RewardKind({ saved }: { saved: { requiresMobileNumber: boolean } | undefined }) {
  if (!saved) {
    return <span className="text-sm text-muted">Checked with the engine when you save</span>
  }
  return (
    <span className="text-sm">
      {saved.requiresMobileNumber
        ? "Payout to the customer's mobile number"
        : 'Voucher code (no mobile number needed)'}
    </span>
  )
}
