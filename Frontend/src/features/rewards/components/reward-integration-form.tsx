import { zodResolver } from '@hookform/resolvers/zod'
import { CircleAlert, CircleCheck, Plus, Trash2 } from 'lucide-react'
import { Controller, useFieldArray, useForm } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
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
 * Super admin: which engine client a bank signs as, the name of its secret in server
 * configuration, whether issuing is on, and the rewards it may issue. The secret value is never
 * typed or shown here: it is set on the server (see HANDOFF.md, "Provisioning a bank").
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
      secretReference: integration.secretReference ?? '',
      isActive: integration.configured ? integration.isActive : true,
      products: integration.products.map((p) => ({ ...p })),
    },
  })
  const { errors, isSubmitting } = form.formState
  const rows = useFieldArray({ control: form.control, name: 'products' })
  const listError = errors.products?.root?.message ?? errors.products?.message

  return (
    <form
      noValidate
      className="flex flex-col gap-5"
      onSubmit={form.handleSubmit(async (values) => {
        const failure = await onSubmit(values)
        if (failure) applyFormErrors(form.setError, failure)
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

      <Field
        id="secret-reference"
        label="Secret reference"
        error={errors.secretReference}
        hint="The secret's name on the server (RewardEngine__Secrets__<name>), not the secret itself."
      >
        <Input
          id="secret-reference"
          autoComplete="off"
          spellCheck={false}
          className="font-mono"
          aria-invalid={!!errors.secretReference}
          {...form.register('secretReference')}
        />
      </Field>

      {integration.configured &&
        (integration.secretAvailable ? (
          <p className="flex items-center gap-2 text-sm text-success">
            <CircleCheck className="size-4" /> The server has a secret for the saved reference.
          </p>
        ) : (
          <p className="flex items-center gap-2 text-sm text-danger">
            <CircleAlert className="size-4" /> The server has no secret for the saved reference.
            Issuing won&apos;t work until it is set.
          </p>
        ))}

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
                <label className="flex items-center gap-2 text-sm">
                  <Checkbox {...form.register(`products.${i}.requiresMobileNumber`)} />
                  Payout to a mobile number (Khalti top-up)
                </label>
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
          Removing a reward switches it off; past issuances keep it.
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
