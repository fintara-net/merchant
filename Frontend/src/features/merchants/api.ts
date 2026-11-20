import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { organisationKeys } from '@/features/organisations'
import { api } from '@/lib/api-client'
import {
  onboardingSchema,
  type CompanyFormValues,
  type MerchantOnboarding,
  type OnboardingStepKey,
} from './onboarding'
import { merchantSchema } from './schemas'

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

/** Switches an onboarded merchant on or off */
export function useSetMerchantActive() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api.post(`/merchants/${id}/${active ? 'activate' : 'deactivate'}`, merchantSchema),
    onSuccess: () => invalidateAll(queryClient),
  })
}

// ── Onboarding: each step is saved to the server on "Save and continue" ──

export const onboardingQueryOptions = (id: string) =>
  queryOptions({
    queryKey: [...merchantKeys.all, id, 'onboarding'] as const,
    queryFn: ({ signal }) => api.get(`/merchants/${id}/onboarding`, onboardingSchema, { signal }),
  })

/** Steps saved with PUT /merchants/{id}/onboarding/{step}; the body is that step's form values */
export type SavableStep = Exclude<OnboardingStepKey, 'review'>

function useOnboardingMutation<T>(mutationFn: (args: T) => Promise<MerchantOnboarding>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSuccess: (saved) => {
      queryClient.setQueryData(onboardingQueryOptions(saved.id).queryKey, saved)
      return invalidateAll(queryClient)
    },
  })
}

/** Step 1 for a new merchant: saves the company and creates the merchant as a draft */
export const useStartOnboarding = () =>
  useOnboardingMutation((values: CompanyFormValues) =>
    api.post('/merchants/onboarding', onboardingSchema, { body: values }),
  )

/** Saves one step of a merchant already being onboarded */
export const useSaveOnboardingStep = () =>
  useOnboardingMutation(({ id, step, body }: { id: string; step: SavableStep; body: unknown }) =>
    api.put(`/merchants/${id}/onboarding/${step}`, onboardingSchema, { body }),
  )

/** Every step is done: sends the merchant for approval */
export const useSubmitOnboarding = () =>
  useOnboardingMutation((id: string) =>
    api.post(`/merchants/${id}/onboarding/submit`, onboardingSchema),
  )

/** Approves a submitted merchant, making it active so it can have users */
export const useApproveMerchant = () =>
  useOnboardingMutation((id: string) => api.post(`/merchants/${id}/approve`, onboardingSchema))
