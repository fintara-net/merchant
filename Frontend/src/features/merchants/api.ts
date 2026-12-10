import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { organisationKeys } from '@/features/organisations'
import { api } from '@/lib/api-client'
import { saveFile } from '@/lib/save-file'
import {
  onboardingSchema,
  type CompanyFormValues,
  type DocumentKind,
  type DocumentValue,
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

// ── Files ─────────────────────────────────────────────────────

const uploadSchema = z.object({
  id: z.string(),
  fileName: z.string(),
  contentType: z.string(),
  sizeBytes: z.number(),
})

/**
 * Uploads a picked file straight away, to private storage. It's attached when the step is
 * saved, by sending the returned value (with its uploadId) in the document's field.
 */
export async function uploadDocument(
  merchantId: string,
  kind: DocumentKind,
  file: File,
): Promise<DocumentValue> {
  const form = new FormData()
  form.append('kind', kind)
  form.append('file', file)
  const uploaded = await api.post(`/merchants/${merchantId}/onboarding/files`, uploadSchema, {
    body: form,
  })
  return {
    fileName: uploaded.fileName,
    contentType: uploaded.contentType,
    sizeBytes: uploaded.sizeBytes,
    uploadId: uploaded.id,
  }
}

/** Saves a stored document to the user's computer (signed in: these are never public) */
export async function downloadDocument(merchantId: string, path: string, fallbackName: string) {
  const file = await api.download(`/merchants/${merchantId}/onboarding/documents/${path}`)
  saveFile(file.blob, file.fileName ?? fallbackName)
}
