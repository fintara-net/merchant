import { zodResolver } from '@hookform/resolvers/zod'
import { useRef } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Field } from '@/components/ui/field'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { NetworkError } from '@/lib/api-client'
import { applyFormErrors, formErrorsFrom } from '@/lib/form-errors'
import { useIssueReward } from '../api'
import { attemptFor, type Attempt } from '../attempt'
import {
  issueRewardFormSchema,
  type IssueRewardFormValues,
  type RewardIssuance,
  type RewardProduct,
} from '../schemas'

const EMPTY: IssueRewardFormValues = { productCode: '', mobileNumber: '', customerReference: '' }

/**
 * Chooses a reward and the customer's details, then issues it once. Nothing is shown as issued
 * until the server answers; a lost answer keeps the details and the same attempt key, so
 * pressing again can't issue a second reward.
 */
export function IssueRewardForm({
  products,
  onIssued,
}: {
  products: readonly RewardProduct[]
  /** The server's answer: issued, failed, or needing a check */
  onIssued: (issuance: RewardIssuance) => void
}) {
  const issue = useIssueReward()
  const attempt = useRef<Attempt | null>(null)
  const form = useForm<IssueRewardFormValues>({
    resolver: zodResolver(issueRewardFormSchema(products)),
    defaultValues: {
      ...EMPTY,
      productCode: products.length === 1 ? (products[0]?.code ?? '') : '',
    },
  })
  const { errors, isSubmitting } = form.formState
  const productCode = useWatch({ control: form.control, name: 'productCode' })
  const product = products.find((p) => p.code === productCode)

  // Runs only on submit, so the attempt ref is never read during render
  const onValid = async (values: IssueRewardFormValues) => {
    attempt.current = attemptFor(attempt.current, values)
    try {
      const issuance = await issue.mutateAsync({ idempotencyKey: attempt.current.key, values })
      // A definite answer: the next submit is a new reward
      attempt.current = null
      form.reset({ ...EMPTY, productCode: values.productCode })
      onIssued(issuance)
    } catch (error) {
      const errors = formErrorsFrom(error)
      // A field error means nothing was sent to the engine: start afresh after fixing it
      if (Object.keys(errors.fields).length > 0) attempt.current = null
      if (error instanceof NetworkError) {
        errors.root =
          "No answer from the server. Press Issue reward again with the same details: it won't be issued twice."
      }
      applyFormErrors(form.setError, errors)
    }
  }

  return (
    <form
      noValidate
      className="flex flex-col gap-5"
      onSubmit={(event) => void form.handleSubmit(onValid)(event)}
    >
      <Field id="reward-product" label="Reward" error={errors.productCode}>
        <Select
          id="reward-product"
          aria-invalid={!!errors.productCode}
          {...form.register('productCode')}
        >
          <option value="">Choose a reward</option>
          {products.map((p) => (
            <option key={p.code} value={p.code}>
              {p.name}
            </option>
          ))}
        </Select>
      </Field>

      {product?.requiresMobileNumber && (
        <Field
          id="reward-mobile"
          label="Customer's mobile number"
          error={errors.mobileNumber}
          hint="The top-up goes to this number."
        >
          <Input
            id="reward-mobile"
            inputMode="numeric"
            autoComplete="off"
            maxLength={10}
            placeholder="98XXXXXXXX"
            aria-invalid={!!errors.mobileNumber}
            {...form.register('mobileNumber')}
          />
        </Field>
      )}

      <Field
        id="reward-reference"
        label="Your reference"
        optional
        error={errors.customerReference}
        hint="Your own customer or campaign reference, to find this reward later."
      >
        <Input
          id="reward-reference"
          autoComplete="off"
          maxLength={64}
          aria-invalid={!!errors.customerReference}
          {...form.register('customerReference')}
        />
      </Field>

      <FormError message={errors.root?.message} />

      <div className="flex justify-end">
        <Button type="submit" loading={isSubmitting}>
          Issue reward
        </Button>
      </div>
    </form>
  )
}
