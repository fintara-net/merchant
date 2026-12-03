import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { Segmented } from '@/components/ui/segmented'
import { toast } from '@/components/ui/toast'
import { applyFormErrors } from '@/lib/form-errors'
import { useCategoryMutations } from '../api'
import { ProductError } from '../sample-store'
import type { Category, CategoryInput } from '../types'

type UnitId = 'imei' | 'serial'
const UNIT_OPTIONS: { value: UnitId; label: string }[] = [
  { value: 'imei', label: 'IMEI Number' },
  { value: 'serial', label: 'Serial Number' },
]

const categoryFormSchema = z.object({
  name: z.string().trim().min(1, 'Enter the category name.').max(60, 'The name is too long.'),
  unitId: z.enum(['imei', 'serial']),
})
type CategoryFormValues = z.infer<typeof categoryFormSchema>

const valuesOf = (c: Category | null): CategoryFormValues => ({
  name: c?.name ?? '',
  unitId: c && !c.needsImei ? 'serial' : 'imei',
})

const inputOf = (v: CategoryFormValues): CategoryInput => ({
  name: v.name,
  needsImei: v.unitId === 'imei',
})

/** Add a category (`category` null) or edit one; its slug never changes */
export function CategoryFormDialog({
  open,
  category,
  onClose,
}: {
  open: boolean
  category: Category | null
  onClose: () => void
}) {
  return (
    <Dialog
      variant="sheet"
      open={open}
      onClose={onClose}
      title={category ? 'Edit category' : 'Add category'}
      description={
        category
          ? `${category.name} · ${category.slug}`
          : 'Products can be added to the category once it’s added.'
      }
    >
      {open && <CategoryForm key={category?.slug ?? 'new'} category={category} onDone={onClose} />}
    </Dialog>
  )
}

function CategoryForm({ category, onDone }: { category: Category | null; onDone: () => void }) {
  const { create, update } = useCategoryMutations()
  const form = useForm<CategoryFormValues>({
    resolver: zodResolver(categoryFormSchema),
    defaultValues: valuesOf(category),
  })
  const { errors, isSubmitting } = form.formState

  const save = async (values: CategoryFormValues) => {
    const input = inputOf(values)
    try {
      if (category) await update.mutateAsync({ slug: category.slug, input })
      else await create.mutateAsync(input)
      toast.success(category ? `${input.name} updated` : `${input.name} added`)
      onDone()
    } catch (error) {
      if (error instanceof ProductError) {
        applyFormErrors(form.setError, {
          fields: error.fields,
          root: Object.keys(error.fields).length ? undefined : error.message,
        })
      } else {
        applyFormErrors(form.setError, {
          fields: {},
          root: 'The category couldn’t be saved. Try again.',
        })
      }
    }
  }

  return (
    <form noValidate className="flex flex-col gap-5" onSubmit={form.handleSubmit(save)}>
      <Field id="category-name" label="Category name" error={errors.name}>
        <Input
          id="category-name"
          autoFocus
          placeholder="e.g. Mobile phones"
          aria-invalid={!!errors.name}
          {...form.register('name')}
        />
      </Field>

      <div className="flex flex-col gap-1.5">
        <p className="text-sm font-medium text-foreground">How units are identified</p>
        <Controller
          control={form.control}
          name="unitId"
          render={({ field }) => (
            <Segmented
              label="How units are identified"
              options={UNIT_OPTIONS}
              value={field.value}
              onChange={field.onChange}
              className="self-start"
            />
          )}
        />
        <p className="text-xs text-muted">
          What the store records for each unit at the down payment.
        </p>
      </div>

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onDone}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          {category ? 'Save changes' : 'Add category'}
        </Button>
      </FormActions>
    </form>
  )
}
