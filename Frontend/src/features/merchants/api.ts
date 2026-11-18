import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { organisationKeys } from '@/features/organisations'
import { api } from '@/lib/api-client'
import { merchantSchema, type MerchantFormValues } from './schemas'

export const merchantKeys = {
  all: ['merchants'] as const,
}

export const merchantsQueryOptions = queryOptions({
  queryKey: merchantKeys.all,
  queryFn: ({ signal }) => api.get('/merchants', z.array(merchantSchema), { signal }),
})

const invalidateAll = (queryClient: ReturnType<typeof useQueryClient>) =>
  Promise.all([
    queryClient.invalidateQueries({ queryKey: merchantKeys.all }),
    // The merchant appears in the dropdowns on the Users and Transactions pages
    queryClient.invalidateQueries({ queryKey: organisationKeys.all }),
  ])

/** Adds the merchant only; its users are added in User management */
export function useCreateMerchant() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (values: MerchantFormValues) =>
      api.post('/merchants', merchantSchema, { body: values }),
    onSuccess: () => invalidateAll(queryClient),
  })
}

export function useUpdateMerchant() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, values }: { id: string; values: MerchantFormValues }) =>
      api.put(`/merchants/${id}`, merchantSchema, { body: values }),
    onSuccess: () => invalidateAll(queryClient),
  })
}
