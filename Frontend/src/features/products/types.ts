/**
 * Products: the models a store sells (e.g. "Apple iPhone 16 (128 GB)"), each in a category.
 * One product is sold many times; each sale records that unit's IMEI or serial number on the
 * loan application, not here. Loans reads these to sell on EMI and works out the plans itself.
 * The types come from the schemas that check what the backend sends.
 */
import { z } from 'zod'

export const categorySchema = z.object({
  slug: z.string(),
  name: z.string(),
  needsImei: z.boolean(),
})

/** A brand from GET /brands; products keep the brand's name */
export const brandSchema = z.object({
  slug: z.string(),
  name: z.string(),
})
export type Brand = z.infer<typeof brandSchema>

/** What Fintara fills in to add or rename a brand; the slug is made from the name once */
export const brandInputSchema = brandSchema.pick({ name: true })
export type BrandInput = z.infer<typeof brandInputSchema>

export const productSchema = z.object({
  id: z.string(),
  sku: z.string(),
  name: z.string(),
  brand: z.string(),
  categorySlug: z.string(),
  categoryName: z.string(),
  mrpPaisa: z.number(),
  model: z
    .string()
    .nullish()
    .transform((v) => v ?? undefined)
    .optional(),
  specs: z.array(z.string()),
  imageUrl: z
    .string()
    .nullish()
    .transform((v) => v ?? undefined)
    .optional(),
  active: z.boolean(),
  deviceLockEnabled: z.boolean().default(false),
  ownerMerchantId: z.string().nullable(),
  createdAt: z.string(),
  updatedAt: z.string(),
})

export const catalogSchema = z.object({
  categories: z.array(categorySchema),
  products: z.array(productSchema),
})

/** Units are identified by IMEI (phones, needsImei) or by serial number */
export type Category = z.infer<typeof categorySchema>

/** What the store fills in to add or edit a category; the slug is made from the name once */
export const categoryInputSchema = categorySchema.pick({ name: true, needsImei: true })
export type CategoryInput = z.infer<typeof categoryInputSchema>

/** ownerMerchantId is null for a global (Fintara) product; deviceLockEnabled is phones only */
export type Product = z.infer<typeof productSchema>

/** What the store fills in to add or edit a product; the photo is uploaded separately */
export const productInputSchema = productSchema
  .pick({
    name: true,
    brand: true,
    categorySlug: true,
    mrpPaisa: true,
    model: true,
    specs: true,
    deviceLockEnabled: true,
  })
  .partial({ model: true, specs: true, deviceLockEnabled: true })
export type ProductInput = z.infer<typeof productInputSchema>

export type ProductCatalog = z.infer<typeof catalogSchema>
