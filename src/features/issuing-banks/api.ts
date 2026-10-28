import { queryOptions } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import { paginated } from '@/lib/schemas'

export const issuingBankSchema = z.object({
  id: z.string(),
  name: z.string(),
  code: z.string(),
  country: z.string(),
  active: z.boolean(),
})
export type IssuingBank = z.infer<typeof issuingBankSchema>

export const issuingBanksQueryOptions = (filters: { page?: number; q?: string }) =>
  queryOptions({
    queryKey: ['issuing-banks', 'list', filters] as const,
    queryFn: ({ signal }) =>
      api.get('/issuing-banks', paginated(issuingBankSchema), { query: filters, signal }),
  })
