import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { fieldControl, Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { toast } from '@/components/ui/toast'
import { applyFormErrors } from '@/lib/form-errors'
import { cn } from '@/lib/utils'
import { useProductMutations } from '../api'
import { ProductError } from '../sample-store'
import type { Category, Product, ProductInput } from '../types'
import { ProductImageInput } from './product-image-input'

const MRP_MESSAGE = 'Enter the MRP in whole rupees.'

const productFormSchema = z.object({
  name: z.string().trim().min(1, 'Enter the product name.').max(120, 'The name is too long.'),
  brand: z.string().trim().min(1, 'Enter the brand.').max(60, 'The brand is too long.'),
  categorySlug: z.string().min(1, 'Choose a category.'),
  mrp: z
    .string()
    .trim()
    .regex(/^\d{1,9}$/, MRP_MESSAGE)
    .refine((v) => Number(v) > 0, MRP_MESSAGE),
  model: z.string().trim().max(60, 'The model is too long.'),
  specs: z.string(),
  imageUrl: z.string().optional(),
})
type ProductFormValues = z.infer<typeof productFormSchema>

const valuesOf = (p: Product | null): ProductFormValues => ({
  name: p?.name ?? '',
  brand: p?.brand ?? '',
  categorySlug: p?.categorySlug ?? '',
  mrp: p ? String(p.mrpPaisa / 100) : '',
  model: p?.model ?? '',
  specs: p?.specs?.join('\n') ?? '',
  imageUrl: p?.imageUrl,
})

const inputOf = (v: ProductFormValues): ProductInput => ({
  name: v.name,
  brand: v.brand,
  categorySlug: v.categorySlug,
  mrpPaisa: Number(v.mrp) * 100,
  model: v.model || undefined,
  specs: v.specs
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean),
  imageUrl: v.imageUrl,
})

/** The server names the MRP field mrpPaisa; the form calls it mrp */
const formFieldOf = (field: string) => (field === 'mrpPaisa' ? 'mrp' : field)

/** Add a product (`product` null) or edit one */
export function ProductFormDialog({
  open,
  product,
  categories,
  brands,
  onClose,
}: {
  open: boolean
  product: Product | null
  categories: Category[]
  /** Existing brands, suggested while typing */
  brands: string[]
  onClose: () => void
}) {
  return (
    <Dialog
      variant="sheet"
      open={open}
      onClose={onClose}
      title={product ? 'Edit product' : 'Add product'}
      description={product ? product.name : 'The product can be sold on EMI once it’s added.'}
    >
      {open && (
        <ProductForm
          key={product?.id ?? 'new'}
          product={product}
          categories={categories}
          brands={brands}
          onDone={onClose}
        />
      )}
    </Dialog>
  )
}

function ProductForm({
  product,
  categories,
  brands,
  onDone,
}: {
  product: Product | null
  categories: Category[]
  brands: string[]
  onDone: () => void
}) {
  const { create, update } = useProductMutations()
  const form = useForm<ProductFormValues>({
    resolver: zodResolver(productFormSchema),
    defaultValues: valuesOf(product),
  })
  const { errors, isSubmitting } = form.formState

  const save = async (values: ProductFormValues) => {
    const input = inputOf(values)
    try {
      if (product) await update.mutateAsync({ id: product.id, input })
      else await create.mutateAsync(input)
      toast.success(product ? `${input.name} updated` : `${input.name} added`)
      onDone()
    } catch (error) {
      if (error instanceof ProductError) {
        const fields = Object.fromEntries(
          Object.entries(error.fields).map(([k, v]) => [formFieldOf(k), v]),
        )
        applyFormErrors(form.setError, {
          fields,
          root: Object.keys(fields).length ? undefined : error.message,
        })
      } else {
        applyFormErrors(form.setError, {
          fields: {},
          root: 'The product couldn’t be saved. Try again.',
        })
      }
    }
  }

  return (
    <form noValidate className="flex flex-col gap-5" onSubmit={form.handleSubmit(save)}>
      <Field id="product-name" label="Product name" error={errors.name}>
        <Input
          id="product-name"
          autoFocus
          placeholder="e.g. Apple iPhone 16 (128 GB)"
          aria-invalid={!!errors.name}
          {...form.register('name')}
        />
      </Field>

      <div className="grid gap-5 sm:grid-cols-2">
        <Field id="product-brand" label="Brand" error={errors.brand}>
          <Input
            id="product-brand"
            list="product-brands"
            autoComplete="off"
            placeholder="e.g. Apple"
            aria-invalid={!!errors.brand}
            {...form.register('brand')}
          />
          <datalist id="product-brands">
            {brands.map((b) => (
              <option key={b} value={b} />
            ))}
          </datalist>
        </Field>
        <Field id="product-category" label="Category" error={errors.categorySlug}>
          <Select
            id="product-category"
            aria-invalid={!!errors.categorySlug}
            {...form.register('categorySlug')}
          >
            <option value="">Choose a category</option>
            {categories.map((c) => (
              <option key={c.slug} value={c.slug}>
                {c.name}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      <div className="grid gap-5 sm:grid-cols-2">
        <Field id="product-mrp" label="MRP (Rs.)" error={errors.mrp}>
          <Input
            id="product-mrp"
            inputMode="numeric"
            placeholder="e.g. 187499"
            className="tabular-nums"
            aria-invalid={!!errors.mrp}
            {...form.register('mrp')}
          />
        </Field>
        <Field id="product-model" label="Model number" optional error={errors.model}>
          <Input
            id="product-model"
            autoComplete="off"
            placeholder="e.g. A3287"
            aria-invalid={!!errors.model}
            {...form.register('model')}
          />
        </Field>
      </div>

      <Field id="product-image" label="Image" optional error={errors.imageUrl}>
        <Controller
          control={form.control}
          name="imageUrl"
          render={({ field }) => (
            <ProductImageInput
              id="product-image"
              value={field.value}
              onChange={field.onChange}
              invalid={!!errors.imageUrl}
              disabled={isSubmitting}
            />
          )}
        />
      </Field>

      <Field
        id="product-specs"
        label="Key specs"
        optional
        hint='One per line, e.g. 6.1" display. Shown on the loan application page.'
      >
        <textarea
          id="product-specs"
          rows={5}
          className={cn(fieldControl, 'h-auto py-2')}
          {...form.register('specs')}
        />
      </Field>

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onDone}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          {product ? 'Save changes' : 'Add product'}
        </Button>
      </FormActions>
    </form>
  )
}
