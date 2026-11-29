import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api-client'
import {
  rewardCatalogSchema,
  rewardIntegrationSchema,
  rewardIssuancePageSchema,
  rewardIssuanceSchema,
  type IssueRewardFormValues,
  type RewardIntegrationFormValues,
  type RewardSearch,
} from './schemas'

export const rewardKeys = {
  all: ['rewards'] as const,
  catalog: ['rewards', 'catalog'] as const,
  list: ['rewards', 'issuances'] as const,
  issuance: (id: string) => ['rewards', 'issuance', id] as const,
  integration: (bankId: string) => ['rewards', 'integration', bankId] as const,
}

/** The rewards this user's bank may issue. The server works out the bank from the sign-in. */
export const rewardCatalogQueryOptions = queryOptions({
  queryKey: rewardKeys.catalog,
  queryFn: ({ signal }) => api.get('/rewards/catalog', rewardCatalogSchema, { signal }),
})

export const rewardIssuancesQueryOptions = (search: RewardSearch) =>
  queryOptions({
    queryKey: [...rewardKeys.list, search] as const,
    queryFn: ({ signal }) =>
      api.get('/rewards/issuances', rewardIssuancePageSchema, {
        signal,
        query: {
          status: search.status,
          bank: search.bank,
          q: search.q,
          page: search.page,
          pageSize: search.pageSize,
        },
      }),
    placeholderData: keepPreviousData,
  })

export const rewardIssuanceQueryOptions = (id: string) =>
  queryOptions({
    queryKey: rewardKeys.issuance(id),
    queryFn: ({ signal }) => api.get(`/rewards/issuances/${id}`, rewardIssuanceSchema, { signal }),
    // Still with the engine: look again shortly
    refetchInterval: (query) => (query.state.data?.status === 'pending' ? 3000 : false),
  })

/**
 * Issues one reward. `idempotencyKey` identifies the attempt: sending the same key again (after a
 * lost answer) returns the first result instead of issuing a second reward. Never retried
 * automatically.
 */
export function useIssueReward() {
  const queryClient = useQueryClient()
  return useMutation({
    retry: false,
    mutationFn: ({
      idempotencyKey,
      values,
    }: {
      idempotencyKey: string
      values: IssueRewardFormValues
    }) =>
      api.post('/rewards/issuances', rewardIssuanceSchema, {
        body: {
          idempotencyKey,
          productCode: values.productCode,
          mobileNumber: values.mobileNumber || null,
          customerReference: values.customerReference || null,
        },
      }),
    onSuccess: (issuance) => {
      queryClient.setQueryData(rewardKeys.issuance(issuance.id), issuance)
      return queryClient.invalidateQueries({ queryKey: rewardKeys.list })
    },
  })
}

export const rewardIntegrationQueryOptions = (bankId: string) =>
  queryOptions({
    queryKey: rewardKeys.integration(bankId),
    queryFn: ({ signal }) =>
      api.get(`/issuing-banks/${bankId}/reward-integration`, rewardIntegrationSchema, { signal }),
  })

/** Super admin: saves a bank's engine client, secret reference, on/off and reward list */
export function useSaveRewardIntegration(bankId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (values: RewardIntegrationFormValues) =>
      api.put(`/issuing-banks/${bankId}/reward-integration`, rewardIntegrationSchema, {
        body: values,
      }),
    onSuccess: (integration) => {
      queryClient.setQueryData(rewardKeys.integration(bankId), integration)
    },
  })
}
