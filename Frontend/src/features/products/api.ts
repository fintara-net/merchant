import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import { markProductCatalogStale } from './catalog-cache'
import type { CategoryInput, ProductCatalog, ProductInput } from './types'

const categorySchema = z.object({ slug: z.string(), name: z.string(), needsImei: z.boolean() })

const productSchema = z.object({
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
    .transform((v) => v ?? undefined),
  specs: z.array(z.string()),
  imageUrl: z
    .string()
    .nullish()
    .transform((v) => v ?? undefined),
  active: z.boolean(),
  deviceLockEnabled: z.boolean().default(false),
  ownerMerchantId: z.string().nullable(),
  createdAt: z.string(),
  updatedAt: z.string(),
})

const catalogSchema = z.object({
  categories: z.array(categorySchema),
  products: z.array(productSchema),
})

export const productsApi = {
  catalog: (signal?: AbortSignal): Promise<ProductCatalog> =>
    api.get('/products/catalog', catalogSchema, { signal }),
  create: (input: ProductInput) => api.post('/products', productSchema, { body: input }),
  update: (id: string, input: ProductInput) =>
    api.put(`/products/${id}`, productSchema, { body: input }),
  setActive: (id: string, active: boolean) =>
    api.post(`/products/${id}/${active ? 'activate' : 'deactivate'}`, productSchema),
  /** Archives it: hidden everywhere but kept for past sales and reports */
  remove: (id: string) => api.delete(`/products/${id}`, null),
  setImage: (id: string, image: Blob) => {
    const body = new FormData()
    body.append('file', image, `photo.${image.type.split('/')[1] ?? 'webp'}`)
    return api.put(`/products/${id}/image`, productSchema, { body })
  },
  removeImage: (id: string) => api.delete(`/products/${id}/image`, productSchema),
}

export const categoriesApi = {
  create: (input: CategoryInput) =>
    api.post('/product-categories', categorySchema, { body: input }),
  update: (slug: string, input: CategoryInput) =>
    api.put(`/product-categories/${slug}`, categorySchema, { body: input }),
  remove: (slug: string) => api.delete(`/product-categories/${slug}`, null),
}

export const productKeys = {
  all: ['products'] as const,
  catalog: ['products', 'catalog'] as const,
}

export const productCatalogQueryOptions = queryOptions({
  queryKey: productKeys.catalog,
  queryFn: ({ signal }) => productsApi.catalog(signal),
  staleTime: 30_000,
})

/** Products and Loans both show products, so both are refreshed after a change */
function useRefreshProducts() {
  const queryClient = useQueryClient()
  return () => {
    markProductCatalogStale()
    return Promise.all([
      queryClient.invalidateQueries({ queryKey: productKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['loans'] }),
    ])
  }
}

/** Add, edit, activate, delete and change the photo */
export function useProductMutations() {
  const onSuccess = useRefreshProducts()
  return {
    create: useMutation({
      mutationFn: (input: ProductInput) => productsApi.create(input),
      onSuccess,
    }),
    update: useMutation({
      mutationFn: ({ id, input }: { id: string; input: ProductInput }) =>
        productsApi.update(id, input),
      onSuccess,
    }),
    setActive: useMutation({
      mutationFn: ({ id, active }: { id: string; active: boolean }) =>
        productsApi.setActive(id, active),
      onSuccess,
    }),
    remove: useMutation({ mutationFn: (id: string) => productsApi.remove(id), onSuccess }),
    setImage: useMutation({
      mutationFn: ({ id, image }: { id: string; image: Blob }) => productsApi.setImage(id, image),
      onSuccess,
    }),
    removeImage: useMutation({
      mutationFn: (id: string) => productsApi.removeImage(id),
      onSuccess,
    }),
  }
}

/** Add, edit and delete categories */
export function useCategoryMutations() {
  const onSuccess = useRefreshProducts()
  return {
    create: useMutation({
      mutationFn: (input: CategoryInput) => categoriesApi.create(input),
      onSuccess,
    }),
    update: useMutation({
      mutationFn: ({ slug, input }: { slug: string; input: CategoryInput }) =>
        categoriesApi.update(slug, input),
      onSuccess,
    }),
    remove: useMutation({ mutationFn: (slug: string) => categoriesApi.remove(slug), onSuccess }),
  }
}
