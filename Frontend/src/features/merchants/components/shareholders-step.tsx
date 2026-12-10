import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useFieldArray, useForm, useWatch } from 'react-hook-form'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { applyFormErrors } from '@/lib/form-errors'
import { cn } from '@/lib/utils'
import {
  emptyShareholder,
  MAX_SHAREHOLDERS,
  sampleShareholders,
  shareholdersFormSchema,
  shareTotal,
  type ShareholdersFormInput,
  type ShareholdersFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import type { StepProps } from './company-step'
import { CountSelect, FileField, FormSection, StepFields, StepFooter } from './onboarding-ui'

/** Onboarding step 2: who owns the company, and its registration and PAN/VAT papers */
export function ShareholdersStep({
  defaultValues,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<ShareholdersFormValues> & { defaultValues: ShareholdersFormInput }) {
  const form = useForm<ShareholdersFormInput, unknown, ShareholdersFormValues>({
    resolver: zodResolver(shareholdersFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting, isDirty } = form.formState
  useReportDirty(isDirty, onDirtyChange)
  const rows = useFieldArray({ control: form.control, name: 'shareholders' })
  const shares = useWatch({ control: form.control, name: 'shareholders' }).map(
    (s) => s.sharePercent,
  )
  const total = shareTotal(shares)

  // Changing the number adds empty rows or removes rows from the end
  const setCount = (count: number) => {
    if (count > rows.fields.length) {
      rows.append(Array.from({ length: count - rows.fields.length }, emptyShareholder))
    } else {
      rows.remove(Array.from({ length: rows.fields.length - count }, (_, i) => count + i))
    }
  }

  const listError = errors.shareholders?.root?.message ?? errors.shareholders?.message

  return (
    <form
      noValidate
      className="flex flex-col gap-6"
      onSubmit={form.handleSubmit(async (values) => {
        const failure = await onSave(values)
        if (failure) applyFormErrors(form.setError, failure)
      })}
    >
      <StepFields readOnly={readOnly}>
        <div className="flex flex-wrap items-end justify-between gap-4">
          <CountSelect
            id="shareholder-count"
            label="Number of shareholders"
            value={rows.fields.length}
            min={1}
            max={MAX_SHAREHOLDERS}
            onChange={setCount}
          />
          <p className={cn('text-sm font-medium', total === 100 ? 'text-success' : 'text-muted')}>
            Total {total}% of 100%
          </p>
        </div>
        {listError && <p className="text-xs font-medium text-danger">{listError}</p>}

        {rows.fields.map((row, i) => {
          const e = errors.shareholders?.[i]
          return (
            <FormSection key={row.id} title={`Shareholder ${i + 1}`}>
              <div className="grid gap-4 sm:grid-cols-[1fr_9rem]">
                <Field id={`holder-${i}-name`} label="Full name" error={e?.name}>
                  <Input
                    id={`holder-${i}-name`}
                    autoComplete="off"
                    placeholder="Enter full name"
                    aria-invalid={!!e?.name}
                    {...form.register(`shareholders.${i}.name`)}
                  />
                </Field>
                <Field id={`holder-${i}-share`} label="Share (%)" error={e?.sharePercent}>
                  <Input
                    id={`holder-${i}-share`}
                    inputMode="decimal"
                    autoComplete="off"
                    placeholder="e.g. 50"
                    aria-invalid={!!e?.sharePercent}
                    {...form.register(`shareholders.${i}.sharePercent`)}
                  />
                </Field>
              </div>
              <div className="grid gap-4 sm:grid-cols-2">
                <Field id={`holder-${i}-phone`} label="Phone number" error={e?.phoneNumber}>
                  <Input
                    id={`holder-${i}-phone`}
                    type="tel"
                    inputMode="numeric"
                    maxLength={10}
                    autoComplete="off"
                    placeholder="Enter 10-digit mobile number"
                    aria-invalid={!!e?.phoneNumber}
                    {...form.register(`shareholders.${i}.phoneNumber`)}
                  />
                </Field>
                <Field id={`holder-${i}-email`} label="Email" error={e?.email}>
                  <Input
                    id={`holder-${i}-email`}
                    type="email"
                    autoComplete="off"
                    placeholder="Enter email"
                    aria-invalid={!!e?.email}
                    {...form.register(`shareholders.${i}.email`)}
                  />
                </Field>
              </div>
            </FormSection>
          )
        })}

        <FormSection title="Company documents">
          <div className="grid gap-4 sm:grid-cols-2">
            <Controller
              control={form.control}
              name="registrationCertificate"
              render={({ field, fieldState }) => (
                <FileField
                  label="Company registration certificate"
                  kind="registration"
                  value={field.value}
                  onChange={field.onChange}
                  error={fieldState.error?.message}
                  disabled={readOnly}
                />
              )}
            />
            <Controller
              control={form.control}
              name="panVatCertificate"
              render={({ field, fieldState }) => (
                <FileField
                  label="PAN/VAT certificate"
                  kind="pan-vat"
                  value={field.value}
                  onChange={field.onChange}
                  error={fieldState.error?.message}
                  disabled={readOnly}
                />
              )}
            />
          </div>
        </FormSection>
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() =>
          form.reset(
            {
              ...sampleShareholders(),
              // Files can't be made up: keep the ones already attached
              registrationCertificate: form.getValues('registrationCertificate'),
              panVatCertificate: form.getValues('panVatCertificate'),
            },
            { keepDefaultValues: true },
          )
        }
      />
    </form>
  )
}
