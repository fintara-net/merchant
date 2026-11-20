import { zodResolver } from '@hookform/resolvers/zod'
import {
  useFieldArray,
  useForm,
  type Control,
  type FieldErrors,
  type UseFormRegister,
} from 'react-hook-form'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { applyFormErrors } from '@/lib/form-errors'
import {
  emptyBranch,
  emptyOutlet,
  MAX_BRANCHES,
  MAX_OUTLETS_PER_BRANCH,
  outletsFormSchema,
  sampleOutlets,
  type OutletsFormInput,
  type OutletsFormValues,
} from '../onboarding'
import { useReportDirty } from '../use-report-dirty'
import type { StepProps } from './company-step'
import { CountSelect, FormSection, StepFields, StepFooter } from './onboarding-ui'

/** Onboarding step 4: branches, their outlets, and each outlet's terminals */
export function OutletsStep({
  defaultValues,
  readOnly,
  onSave,
  onBack,
  onNext,
  onDirtyChange,
}: StepProps<OutletsFormValues> & { defaultValues: OutletsFormInput }) {
  const form = useForm<OutletsFormInput, unknown, OutletsFormValues>({
    resolver: zodResolver(outletsFormSchema),
    defaultValues,
  })
  const { errors, isSubmitting, isDirty } = form.formState
  useReportDirty(isDirty, onDirtyChange)
  const branches = useFieldArray({ control: form.control, name: 'branches' })

  const setCount = (count: number) => {
    if (count > branches.fields.length) {
      branches.append(Array.from({ length: count - branches.fields.length }, emptyBranch))
    } else {
      branches.remove(Array.from({ length: branches.fields.length - count }, (_, i) => count + i))
    }
  }

  const listError = errors.branches?.root?.message ?? errors.branches?.message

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
        <CountSelect
          id="branch-count"
          label="Number of branches"
          value={branches.fields.length}
          min={1}
          max={MAX_BRANCHES}
          onChange={setCount}
        />
        {listError && <p className="text-xs font-medium text-danger">{listError}</p>}

        {branches.fields.map((branch, i) => (
          <BranchFields
            key={branch.id}
            index={i}
            control={form.control}
            register={form.register}
            errors={errors}
          />
        ))}
      </StepFields>

      <FormError message={errors.root?.message} />

      <StepFooter
        onBack={onBack}
        saving={isSubmitting}
        readOnly={readOnly}
        onNext={onNext}
        onFillSample={() => form.reset(sampleOutlets(), { keepDefaultValues: true })}
      />
    </form>
  )
}

function BranchFields({
  index,
  control,
  register,
  errors,
}: {
  index: number
  control: Control<OutletsFormInput, unknown, OutletsFormValues>
  register: UseFormRegister<OutletsFormInput>
  errors: FieldErrors<OutletsFormInput>
}) {
  const outlets = useFieldArray({ control, name: `branches.${index}.outlets` })
  const e = errors.branches?.[index]

  const setCount = (count: number) => {
    if (count > outlets.fields.length) {
      outlets.append(Array.from({ length: count - outlets.fields.length }, emptyOutlet))
    } else {
      outlets.remove(Array.from({ length: outlets.fields.length - count }, (_, i) => count + i))
    }
  }

  return (
    <FormSection title={`Branch ${index + 1}`}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field id={`branch-${index}-name`} label="Branch name" error={e?.name}>
          <Input
            id={`branch-${index}-name`}
            autoComplete="off"
            placeholder="e.g. Kathmandu"
            aria-invalid={!!e?.name}
            {...register(`branches.${index}.name`)}
          />
        </Field>
        <Field id={`branch-${index}-phone`} label="Contact number" error={e?.contactNumber}>
          <Input
            id={`branch-${index}-phone`}
            type="tel"
            autoComplete="off"
            placeholder="e.g. 01-4412345"
            aria-invalid={!!e?.contactNumber}
            {...register(`branches.${index}.contactNumber`)}
          />
        </Field>
      </div>

      <CountSelect
        id={`branch-${index}-outlet-count`}
        label="Number of outlets"
        value={outlets.fields.length}
        min={0}
        max={MAX_OUTLETS_PER_BRANCH}
        onChange={setCount}
      />

      {outlets.fields.map((outlet, j) => {
        const oe = e?.outlets?.[j]
        const prefix = `branch-${index}-outlet-${j}`
        return (
          <div key={outlet.id} className="flex flex-col gap-4 rounded-md bg-surface-sunken p-4">
            <p className="text-sm font-semibold">Outlet {j + 1}</p>
            <div className="grid gap-4 sm:grid-cols-2">
              <Field id={`${prefix}-name`} label="Outlet name" error={oe?.name}>
                <Input
                  id={`${prefix}-name`}
                  autoComplete="off"
                  placeholder="e.g. New Road"
                  aria-invalid={!!oe?.name}
                  {...register(`branches.${index}.outlets.${j}.name`)}
                />
              </Field>
              <Field id={`${prefix}-phone`} label="Contact number" error={oe?.contactNumber}>
                <Input
                  id={`${prefix}-phone`}
                  type="tel"
                  autoComplete="off"
                  placeholder="e.g. 9801234567"
                  aria-invalid={!!oe?.contactNumber}
                  {...register(`branches.${index}.outlets.${j}.contactNumber`)}
                />
              </Field>
            </div>
            <Field
              id={`${prefix}-terminals`}
              label="Terminal IDs"
              optional
              hint="Separate several with commas. Leave empty if the outlet has no terminal."
              error={oe?.terminals}
            >
              <Input
                id={`${prefix}-terminals`}
                autoComplete="off"
                spellCheck={false}
                placeholder="e.g. TID-0001, TID-0002"
                className="uppercase placeholder:normal-case"
                aria-invalid={!!oe?.terminals}
                {...register(`branches.${index}.outlets.${j}.terminals`)}
              />
            </Field>
          </div>
        )
      })}
    </FormSection>
  )
}
