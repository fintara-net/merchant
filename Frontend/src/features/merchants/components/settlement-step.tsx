import { zodResolver } from '@hookform/resolvers/zod'
import { Plus, Trash2 } from 'lucide-react'
import {
  Controller,
  useFieldArray,
  useForm,
  type Control,
  type FieldErrors,
  type UseFormRegister,
} from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { applyFormErrors } from '@/lib/form-errors'
import {
  emptyAccount,
  outletChoices,
  sampleSettlement,
  settlementFormSchema,
  type AccountFormInput,
  type MerchantOnboarding,
  type SettlementFormInput,
  type SettlementFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import type { StepProps } from './company-step'
import { FileField, FormSection, StepFields, StepFooter } from './onboarding-ui'

type AccountPath = 'company' | `outletAccounts.${number}`

/** Onboarding step 6: where settlements are paid, with a cheque copy to verify each account */
export function SettlementStep({
  onboarding,
  defaultValues,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<SettlementFormValues> & {
  onboarding: MerchantOnboarding
  defaultValues: SettlementFormInput
}) {
  const form = useForm<SettlementFormInput, unknown, SettlementFormValues>({
    resolver: zodResolver(settlementFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting, isDirty } = form.formState
  useReportDirty(isDirty, onDirtyChange)
  const outletAccounts = useFieldArray({ control: form.control, name: 'outletAccounts' })
  const outlets = outletChoices(onboarding)
  const listError = errors.outletAccounts?.root?.message ?? errors.outletAccounts?.message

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
        <FormSection title="Company account">
          <AccountFields
            path="company"
            control={form.control}
            register={form.register}
            errors={errors.company}
            readOnly={readOnly}
          />
        </FormSection>

        <div className="flex flex-col gap-1">
          <h3 className="text-sm font-semibold">Outlet accounts</h3>
          <p className="text-sm text-muted">
            {outlets.length === 0
              ? 'Add outlets in the previous step to give an outlet its own account.'
              : 'Optional. Add one when an outlet is paid into its own account instead of the company’s.'}
          </p>
        </div>
        {listError && <p className="text-xs font-medium text-danger">{listError}</p>}

        {outletAccounts.fields.map((account, i) => {
          const e = errors.outletAccounts?.[i]
          return (
            <FormSection
              key={account.id}
              title={`Outlet account ${i + 1}`}
              aside={
                !readOnly && (
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => outletAccounts.remove(i)}
                    aria-label={`Remove outlet account ${i + 1}`}
                  >
                    <Trash2 /> Remove
                  </Button>
                )
              }
            >
              <Field id={`outlet-account-${i}-outlet`} label="Outlet" error={e?.outletId}>
                <Select
                  id={`outlet-account-${i}-outlet`}
                  aria-invalid={!!e?.outletId}
                  {...form.register(`outletAccounts.${i}.outletId`)}
                >
                  <option value="">Select outlet</option>
                  {outlets.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.label}
                    </option>
                  ))}
                </Select>
              </Field>
              <AccountFields
                path={`outletAccounts.${i}`}
                control={form.control}
                register={form.register}
                errors={e}
                readOnly={readOnly}
              />
            </FormSection>
          )
        })}

        {!readOnly && outlets.length > outletAccounts.fields.length && (
          <div>
            <Button
              variant="outline"
              onClick={() => outletAccounts.append({ outletId: '', ...emptyAccount() })}
            >
              <Plus /> Add outlet account
            </Button>
          </div>
        )}
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() => {
          const sample = sampleSettlement(onboarding)
          // Files can't be made up: keep the company account's cheque if one is attached
          sample.company.cheque = form.getValues('company.cheque')
          form.reset(sample, { keepDefaultValues: true })
        }}
      />
    </form>
  )
}

function AccountFields({
  path,
  control,
  register,
  errors,
  readOnly,
}: {
  path: AccountPath
  control: Control<SettlementFormInput, unknown, SettlementFormValues>
  register: UseFormRegister<SettlementFormInput>
  errors?: FieldErrors<AccountFormInput>
  readOnly: boolean
}) {
  const id = path.replace('.', '-')
  return (
    <>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field id={`${id}-bank`} label="Bank name" error={errors?.bankName}>
          <Input
            id={`${id}-bank`}
            autoComplete="off"
            placeholder="e.g. Nabil Bank"
            aria-invalid={!!errors?.bankName}
            {...register(`${path}.bankName`)}
          />
        </Field>
        <Field id={`${id}-bank-branch`} label="Bank branch" error={errors?.bankBranch}>
          <Input
            id={`${id}-bank-branch`}
            autoComplete="off"
            placeholder="e.g. Kathmandu"
            aria-invalid={!!errors?.bankBranch}
            {...register(`${path}.bankBranch`)}
          />
        </Field>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field id={`${id}-account-name`} label="Account name" error={errors?.accountName}>
          <Input
            id={`${id}-account-name`}
            autoComplete="off"
            placeholder="Name on the account"
            aria-invalid={!!errors?.accountName}
            {...register(`${path}.accountName`)}
          />
        </Field>
        <Field id={`${id}-account-number`} label="Account number" error={errors?.accountNumber}>
          <Input
            id={`${id}-account-number`}
            autoComplete="off"
            spellCheck={false}
            placeholder="Enter account number"
            aria-invalid={!!errors?.accountNumber}
            {...register(`${path}.accountNumber`)}
          />
        </Field>
      </div>
      <Controller
        control={control}
        name={`${path}.cheque`}
        render={({ field, fieldState }) => (
          <FileField
            label="Copy of a cheque"
            kind="cheque"
            value={field.value}
            onChange={field.onChange}
            error={fieldState.error?.message}
            disabled={readOnly}
          />
        )}
      />
    </>
  )
}
