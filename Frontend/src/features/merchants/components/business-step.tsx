import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Select } from '@/components/ui/select'
import { applyFormErrors } from '@/lib/form-errors'
import {
  BUSINESS_NATURES,
  BUSINESS_TYPES,
  businessFormSchema,
  sampleBusiness,
  type BusinessFormInput,
  type BusinessFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import type { StepProps } from './company-step'
import { StepFields, StepFooter } from './onboarding-ui'

/** Onboarding step 5: the merchant's legal form and what it sells */
export function BusinessStep({
  defaultValues,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<BusinessFormValues> & { defaultValues: BusinessFormInput }) {
  const form = useForm<BusinessFormInput, unknown, BusinessFormValues>({
    resolver: zodResolver(businessFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting, isDirty } = form.formState
  useReportDirty(isDirty, onDirtyChange)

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
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="business-type" label="Type of business" error={errors.businessType}>
            <Select
              id="business-type"
              aria-invalid={!!errors.businessType}
              {...form.register('businessType')}
            >
              <option value="">Select type of business</option>
              {BUSINESS_TYPES.map((t) => (
                <option key={t.value} value={t.value}>
                  {t.label}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="business-nature" label="Nature of business" error={errors.businessNature}>
            <Select
              id="business-nature"
              aria-invalid={!!errors.businessNature}
              {...form.register('businessNature')}
            >
              <option value="">Select nature of business</option>
              {BUSINESS_NATURES.map((n) => (
                <option key={n.value} value={n.value}>
                  {n.label}
                </option>
              ))}
            </Select>
          </Field>
        </div>
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() => form.reset(sampleBusiness(), { keepDefaultValues: true })}
      />
    </form>
  )
}
