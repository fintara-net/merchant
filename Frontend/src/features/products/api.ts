import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { sampleCategories, sampleProducts } from './sample-store'
import type { CategoryInput, ProductInput } from './types'

/** Swap for the products API client once the backend has it; the screens don't change */
export const productsApi = sampleProducts
export const categoriesApi = sampleCategories

export const productKeys = {
  all: ['products'] as const,
  catalog: ['products', 'catalog'] as const,
}

export const productCatalogQueryOptions = queryOptions({
  queryKey: productKeys.catalog,
  queryFn: () => productsApi.catalog(),
})

/** Add, edit, activate and delete; Loans reads the products too, so its data is refreshed as well */
export function useProductMutations() {
  const queryClient = useQueryClient()
  const onSuccess = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: productKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['loans'] }),
    ])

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
    remove: useMutation({
      mutationFn: (id: string) => productsApi.remove(id),
      onSuccess,
    }),
  }
}

export function useCategoryMutations() {
  const queryClient = useQueryClient()
  const onSuccess = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: productKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['loans'] }),
    ])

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
    remove: useMutation({
      mutationFn: (slug: string) => categoriesApi.remove(slug),
      onSuccess,
    }),
  }
}
