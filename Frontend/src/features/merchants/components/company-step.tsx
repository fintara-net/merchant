import { zodResolver } from '@hookform/resolvers/zod'
import { useForm, useWatch } from 'react-hook-form'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { applyFormErrors, type FormErrors } from '@/lib/form-errors'
import {
  companyFormSchema,
  nepalToday,
  sampleCompany,
  yearsSince,
  type CompanyFormInput,
  type CompanyFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import { StepFields, StepFooter } from './onboarding-ui'

export interface StepProps<Values> {
  /** Onboarding is finished: show the details without letting them change */
  readOnly: boolean
  /** Saves the step; resolves to errors from the server when it fails */
  onSave: (values: Values) => Promise<FormErrors | void>
  onBack?: () => void
  /** Moves on without saving (read-only steps) */
  onNext: () => void
  /** Told whenever the step gains or loses unsaved changes */
  onDirtyChange?: (dirty: boolean) => void
}

const EMPTY: CompanyFormInput = {
  name: '',
  merchantCode: '',
  panNumber: '',
  registrationNumber: '',
  registrationDate: '',
  phoneNumber: '',
  email: '',
}

/** Onboarding step 1: who the company is */
export function CompanyStep({
  defaultValues = EMPTY,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<CompanyFormValues> & { defaultValues?: CompanyFormInput }) {
  const form = useForm<CompanyFormInput, unknown, CompanyFormValues>({
    resolver: zodResolver(companyFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting, isDirty } = form.formState
  useReportDirty(isDirty, onDirtyChange)
  const registered = useWatch({ control: form.control, name: 'registrationDate' })
  const years = yearsSince(registered)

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
        <Field id="company-name" label="Company name" error={errors.name}>
          <Input
            id="company-name"
            autoFocus={!readOnly}
            autoComplete="organization"
            placeholder="Enter registered company name"
            aria-invalid={!!errors.name}
            {...form.register('name')}
          />
        </Field>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field
            id="company-code"
            label="Merchant code"
            hint="The MID its transactions carry"
            error={errors.merchantCode}
          >
            <Input
              id="company-code"
              maxLength={20}
              autoComplete="off"
              spellCheck={false}
              placeholder="Enter merchant code"
              className="uppercase placeholder:normal-case"
              aria-invalid={!!errors.merchantCode}
              {...form.register('merchantCode')}
            />
          </Field>
          <Field id="company-pan" label="PAN/VAT number" error={errors.panNumber}>
            <Input
              id="company-pan"
              inputMode="numeric"
              maxLength={9}
              autoComplete="off"
              placeholder="Enter 9-digit PAN/VAT"
              aria-invalid={!!errors.panNumber}
              {...form.register('panNumber')}
            />
          </Field>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field
            id="company-registration"
            label="Company registration number"
            error={errors.registrationNumber}
          >
            <Input
              id="company-registration"
              maxLength={50}
              autoComplete="off"
              placeholder="Enter registration number"
              aria-invalid={!!errors.registrationNumber}
              {...form.register('registrationNumber')}
            />
          </Field>
          <Field
            id="company-registered-on"
            label="Registration date"
            hint={
              years === null
                ? undefined
                : years === 0
                  ? 'Registered less than a year ago'
                  : `Registered ${years} ${years === 1 ? 'year' : 'years'} ago`
            }
            error={errors.registrationDate}
          >
            <Input
              id="company-registered-on"
              type="date"
              min="1900-01-01"
              max={nepalToday()}
              aria-invalid={!!errors.registrationDate}
              {...form.register('registrationDate')}
            />
          </Field>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="company-phone" label="Company phone" error={errors.phoneNumber}>
            <Input
              id="company-phone"
              type="tel"
              inputMode="numeric"
              maxLength={10}
              autoComplete="tel"
              placeholder="Enter 10-digit mobile number"
              aria-invalid={!!errors.phoneNumber}
              {...form.register('phoneNumber')}
            />
          </Field>
          <Field id="company-email" label="Company email" error={errors.email}>
            <Input
              id="company-email"
              type="email"
              autoComplete="email"
              placeholder="Enter company email"
              aria-invalid={!!errors.email}
              {...form.register('email')}
            />
          </Field>
        </div>
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() => form.reset(sampleCompany(), { keepDefaultValues: true })}
      />
    </form>
  )
}
