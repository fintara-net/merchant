import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { applyFormErrors, type FormErrors } from '@/lib/form-errors'
import { Field } from '@/components/ui/field'
import { Input, Label } from '@/components/ui/input'
import { Switch } from '@/components/ui/switch'
import { merchantFormSchema, type MerchantFormInput, type MerchantFormValues } from '../schemas'

interface MerchantFormProps {
  defaultValues?: MerchantFormInput
  submitLabel: string
  /** Saves; resolves to errors from the server (e.g. duplicates) when it fails */
  onSubmit: (values: MerchantFormValues) => Promise<FormErrors | void>
  onCancel: () => void
}

const EMPTY: MerchantFormInput = {
  name: '',
  merchantCode: '',
  panNumber: '',
  phoneNumber: '',
  email: '',
  status: 'active',
}

export function MerchantForm({
  defaultValues = EMPTY,
  submitLabel,
  onSubmit,
  onCancel,
}: MerchantFormProps) {
  const form = useForm<MerchantFormInput, unknown, MerchantFormValues>({
    resolver: zodResolver(merchantFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting } = form.formState

  return (
    <form
      noValidate
      className="flex flex-col gap-6"
      onSubmit={form.handleSubmit(async (values) => {
        const errors = await onSubmit(values)
        if (errors) applyFormErrors(form.setError, errors)
      })}
    >
      <div className="flex flex-col gap-4">
        <Field id="merchant-name" label="Merchant name" error={errors.name}>
          <Input
            id="merchant-name"
            autoFocus
            autoComplete="off"
            placeholder="Enter merchant name"
            aria-invalid={!!errors.name}
            {...form.register('name')}
          />
        </Field>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="merchant-code" label="Merchant code" error={errors.merchantCode}>
            <Input
              id="merchant-code"
              maxLength={15}
              autoComplete="off"
              spellCheck={false}
              placeholder="Enter merchant code"
              className="uppercase placeholder:normal-case"
              aria-invalid={!!errors.merchantCode}
              {...form.register('merchantCode')}
            />
          </Field>
          <Field id="merchant-pan" label="PAN/VAT number" error={errors.panNumber}>
            <Input
              id="merchant-pan"
              inputMode="numeric"
              maxLength={9}
              autoComplete="off"
              placeholder="Enter PAN number"
              aria-invalid={!!errors.panNumber}
              {...form.register('panNumber')}
            />
          </Field>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="merchant-phone" label="Phone number" error={errors.phoneNumber}>
            <Input
              id="merchant-phone"
              type="tel"
              inputMode="numeric"
              maxLength={10}
              autoComplete="off"
              placeholder="Enter phone number"
              aria-invalid={!!errors.phoneNumber}
              {...form.register('phoneNumber')}
            />
          </Field>
          <Field id="merchant-email" label="Email" error={errors.email}>
            <Input
              id="merchant-email"
              type="email"
              autoComplete="off"
              placeholder="Enter email address"
              aria-invalid={!!errors.email}
              {...form.register('email')}
            />
          </Field>
        </div>
      </div>

      <Controller
        control={form.control}
        name="status"
        render={({ field }) => (
          <div className="flex items-center justify-between gap-4 rounded-md border border-border p-4">
            <div>
              <Label htmlFor="merchant-status">Active</Label>
              <p className="mt-0.5 text-xs text-muted">
                Turn off to mark this merchant as inactive.
              </p>
            </div>
            <Switch
              id="merchant-status"
              checked={field.value === 'active'}
              onCheckedChange={(on) => field.onChange(on ? 'active' : 'inactive')}
            />
          </div>
        )}
      />

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          {submitLabel}
        </Button>
      </FormActions>
    </form>
  )
}
