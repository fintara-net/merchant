import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api-client'
import { markProductCatalogStale } from './catalog-cache'
import {
  brandSchema,
  categorySchema,
  catalogSchema,
  productSchema,
  type BrandInput,
  type CategoryInput,
  type ProductCatalog,
  type ProductInput,
} from './types'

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

export const brandsApi = {
  list: (signal?: AbortSignal) => api.get('/brands', brandSchema.array(), { signal }),
  create: (input: BrandInput) => api.post('/brands', brandSchema, { body: input }),
  update: (slug: string, input: BrandInput) =>
    api.put(`/brands/${slug}`, brandSchema, { body: input }),
  remove: (slug: string) => api.delete(`/brands/${slug}`, null),
}

export const productKeys = {
  all: ['products'] as const,
  catalog: ['products', 'catalog'] as const,
  brands: ['products', 'brands'] as const,
}

export const brandsQueryOptions = queryOptions({
  queryKey: productKeys.brands,
  queryFn: ({ signal }) => brandsApi.list(signal),
  staleTime: 30_000,
})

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

/** Add, rename and delete brands; a rename reaches the products too */
export function useBrandMutations() {
  const onSuccess = useRefreshProducts()
  return {
    create: useMutation({ mutationFn: (input: BrandInput) => brandsApi.create(input), onSuccess }),
    update: useMutation({
      mutationFn: ({ slug, input }: { slug: string; input: BrandInput }) =>
        brandsApi.update(slug, input),
      onSuccess,
    }),
    remove: useMutation({ mutationFn: (slug: string) => brandsApi.remove(slug), onSuccess }),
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
