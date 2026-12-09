import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { toast } from '@/components/ui/toast'
import { applyFormErrors, formErrorsFrom } from '@/lib/form-errors'
import { useBrandMutations } from '../api'
import type { Brand } from '../types'

const brandFormSchema = z.object({
  name: z.string().trim().min(1, 'Enter the brand name.').max(60, 'The name is too long.'),
})
type BrandFormValues = z.infer<typeof brandFormSchema>

/** Add a brand (`brand` null) or rename one; its slug never changes, and its products follow */
export function BrandFormDialog({
  open,
  brand,
  onClose,
}: {
  open: boolean
  brand: Brand | null
  onClose: () => void
}) {
  return (
    <Dialog
      variant="sheet"
      open={open}
      onClose={onClose}
      title={brand ? 'Edit brand' : 'Add brand'}
      description={
        brand
          ? `${brand.name} · ${brand.slug}. Renaming it renames it on its products too.`
          : 'Products can use the brand once it’s added.'
      }
    >
      {open && <BrandForm key={brand?.slug ?? 'new'} brand={brand} onDone={onClose} />}
    </Dialog>
  )
}

function BrandForm({ brand, onDone }: { brand: Brand | null; onDone: () => void }) {
  const { create, update } = useBrandMutations()
  const form = useForm<BrandFormValues>({
    resolver: zodResolver(brandFormSchema),
    defaultValues: { name: brand?.name ?? '' },
  })
  const { errors, isSubmitting } = form.formState

  const save = async ({ name }: BrandFormValues) => {
    try {
      if (brand) await update.mutateAsync({ slug: brand.slug, input: { name } })
      else await create.mutateAsync({ name })
      toast.success(brand ? `${name} updated` : `${name} added`)
      onDone()
    } catch (error) {
      applyFormErrors(form.setError, formErrorsFrom(error))
    }
  }

  return (
    <form noValidate className="flex flex-col gap-5" onSubmit={form.handleSubmit(save)}>
      <Field id="brand-name" label="Brand name" error={errors.name}>
        <Input
          id="brand-name"
          autoFocus
          placeholder="e.g. Samsung"
          aria-invalid={!!errors.name}
          {...form.register('name')}
        />
      </Field>

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onDone}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          {brand ? 'Save changes' : 'Add brand'}
        </Button>
      </FormActions>
    </form>
  )
}
