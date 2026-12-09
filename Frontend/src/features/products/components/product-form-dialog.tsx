import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { fieldControl, Input, Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { Switch } from '@/components/ui/switch'
import { toast } from '@/components/ui/toast'
import { applyFormErrors, formErrorsFrom, type FormErrors } from '@/lib/form-errors'
import { blobFromDataUrl } from '@/lib/image'
import { cn } from '@/lib/utils'
import { useProductMutations } from '../api'
import type { Category, Product, ProductInput } from '../types'
import { ProductImageInput } from './product-image-input'

const MRP_MESSAGE = 'Enter the MRP in whole rupees.'

const productFormSchema = z.object({
  name: z.string().trim().min(1, 'Enter the product name.').max(120, 'The name is too long.'),
  brand: z.string().trim().min(1, 'Choose a brand.').max(60, 'The brand is too long.'),
  categorySlug: z.string().min(1, 'Choose a category.'),
  mrp: z
    .string()
    .trim()
    .regex(/^\d{1,9}$/, MRP_MESSAGE)
    .refine((v) => Number(v) > 0, MRP_MESSAGE),
  model: z.string().trim().max(60, 'The model is too long.'),
  specs: z.string(),
  imageUrl: z.string().optional(),
  deviceLockEnabled: z.boolean(),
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
  deviceLockEnabled: p?.deviceLockEnabled ?? false,
})

/** Only phones (categories that record an IMEI) can be locked */
const inputOf = (v: ProductFormValues, isPhone: boolean): ProductInput => ({
  name: v.name,
  brand: v.brand,
  categorySlug: v.categorySlug,
  mrpPaisa: Number(v.mrp) * 100,
  model: v.model || undefined,
  specs: v.specs
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean),
  deviceLockEnabled: isPhone && v.deviceLockEnabled,
})

/** The server names the MRP field mrpPaisa; the form calls it mrp */
const formErrorsOf = (error: unknown): FormErrors => {
  const { fields, root } = formErrorsFrom(error)
  return {
    root,
    fields: Object.fromEntries(
      Object.entries(fields).map(([k, v]) => [k === 'mrpPaisa' ? 'mrp' : k, v]),
    ),
  }
}

/** A picked photo is kept as a data URL until it's uploaded */
const isNewImage = (url: string | undefined): url is string => !!url?.startsWith('data:')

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
  /** The brand list to choose from */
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
  const { create, update, setImage, removeImage } = useProductMutations()
  const form = useForm<ProductFormValues>({
    resolver: zodResolver(productFormSchema),
    defaultValues: valuesOf(product),
  })
  const { errors, isSubmitting } = form.formState
  const categorySlug = useWatch({ control: form.control, name: 'categorySlug' })
  const isPhone = categories.find((c) => c.slug === categorySlug)?.needsImei ?? false
  // Once a new product is saved, trying again (e.g. after a failed photo upload) edits it
  const [savedId, setSavedId] = useState<string | null>(product?.id ?? null)

  const save = async (values: ProductFormValues) => {
    const input = inputOf(values, isPhone)
    let id = savedId
    try {
      if (id) await update.mutateAsync({ id, input })
      else {
        id = (await create.mutateAsync(input)).id
        setSavedId(id)
      }
    } catch (error) {
      applyFormErrors(form.setError, formErrorsOf(error))
      return
    }

    // The photo goes up after the details; the product is saved even if it fails
    try {
      if (isNewImage(values.imageUrl)) {
        await setImage.mutateAsync({ id, image: blobFromDataUrl(values.imageUrl) })
      } else if (!values.imageUrl && product?.imageUrl) {
        await removeImage.mutateAsync(id)
      }
    } catch (error) {
      const { fields, root } = formErrorsOf(error)
      applyFormErrors(form.setError, {
        fields: {
          imageUrl: fields.imageUrl ?? root ?? 'The photo couldn’t be uploaded. Try again.',
        },
        root: 'The product was saved, but its photo wasn’t.',
      })
      return
    }

    toast.success(product ? `${input.name} updated` : `${input.name} added`)
    onDone()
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
          <Select id="product-brand" aria-invalid={!!errors.brand} {...form.register('brand')}>
            <option value="">Choose a brand</option>
            {/* A product's brand stays choosable even if it's no longer listed */}
            {[...new Set([...(product ? [product.brand] : []), ...brands])].map((b) => (
              <option key={b} value={b}>
                {b}
              </option>
            ))}
          </Select>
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

      {isPhone && (
        <Controller
          control={form.control}
          name="deviceLockEnabled"
          render={({ field }) => (
            <div className="flex items-center justify-between gap-4 rounded-md border border-border p-4">
              <div>
                <Label htmlFor="product-device-lock">Device lock</Label>
                <p className="mt-0.5 text-xs text-muted">
                  The phone can be locked if the customer misses EMIs. Needs its IMEI.
                </p>
              </div>
              <Switch
                id="product-device-lock"
                checked={field.value}
                onCheckedChange={field.onChange}
              />
            </div>
          )}
        />
      )}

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
