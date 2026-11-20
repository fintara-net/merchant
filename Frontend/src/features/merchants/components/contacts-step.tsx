import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { applyFormErrors } from '@/lib/form-errors'
import {
  CONTACT_ROLES,
  contactsFormSchema,
  sampleContacts,
  type ContactsFormInput,
  type ContactsFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import type { StepProps } from './company-step'
import { FormSection, StepFields, StepFooter } from './onboarding-ui'

/** Onboarding step 3: the merchant's sales, operations and finance people */
export function ContactsStep({
  defaultValues,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<ContactsFormValues> & { defaultValues: ContactsFormInput }) {
  const form = useForm<ContactsFormInput, unknown, ContactsFormValues>({
    resolver: zodResolver(contactsFormSchema),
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
        {CONTACT_ROLES.map(({ key, label }) => {
          const e = errors[key]
          return (
            <FormSection key={key} title={label}>
              <Field id={`contact-${key}-name`} label="Full name" error={e?.name}>
                <Input
                  id={`contact-${key}-name`}
                  autoComplete="off"
                  placeholder="Enter full name"
                  aria-invalid={!!e?.name}
                  {...form.register(`${key}.name`)}
                />
              </Field>
              <div className="grid gap-4 sm:grid-cols-2">
                <Field id={`contact-${key}-phone`} label="Phone number" error={e?.phoneNumber}>
                  <Input
                    id={`contact-${key}-phone`}
                    type="tel"
                    inputMode="numeric"
                    maxLength={10}
                    autoComplete="off"
                    placeholder="Enter 10-digit mobile number"
                    aria-invalid={!!e?.phoneNumber}
                    {...form.register(`${key}.phoneNumber`)}
                  />
                </Field>
                <Field id={`contact-${key}-email`} label="Email" error={e?.email}>
                  <Input
                    id={`contact-${key}-email`}
                    type="email"
                    autoComplete="off"
                    placeholder="Enter email"
                    aria-invalid={!!e?.email}
                    {...form.register(`${key}.email`)}
                  />
                </Field>
              </div>
            </FormSection>
          )
        })}
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() => form.reset(sampleContacts(), { keepDefaultValues: true })}
      />
    </form>
  )
}
