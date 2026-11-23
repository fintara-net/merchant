import {
  keepPreviousData,
  queryOptions,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import { useCallback } from 'react'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import { sampleLos } from './sample-los'
import type { Application, LoanStatus, Stage } from './types'

/**
 * Loans run on the sample LOS for now. To connect the real LOS API, swap `los` for a client
 * with the same functions; the screens don't change.
 */
const los = sampleLos

/** True while the screens show the sample LOS rather than real data */
export const LOANS_USE_SAMPLE_DATA = true

export const loanKeys = {
  all: ['loans'] as const,
  summary: ['loans', 'summary'] as const,
  catalog: ['loans', 'catalog'] as const,
  banks: ['loans', 'banks'] as const,
  list: ['loans', 'applications'] as const,
  application: (id: string) => ['loans', 'application', id] as const,
}

/** Stages where the bank is working, so the screen refreshes itself */
const POLL_STAGES: readonly Stage[] = ['BANK_REVIEW', 'DOWN_PAYMENT_PENDING', 'BOOKING']

export const loanSummaryQueryOptions = queryOptions({
  queryKey: loanKeys.summary,
  queryFn: () => los.summary(),
})

export const catalogQueryOptions = queryOptions({
  queryKey: loanKeys.catalog,
  queryFn: () => los.catalog(),
  staleTime: Infinity,
})

export const quoteQueryOptions = (productId: string, tenure: number) =>
  queryOptions({
    queryKey: ['loans', 'quote', productId, tenure] as const,
    queryFn: () => los.quote(productId, tenure),
    placeholderData: keepPreviousData,
  })

export interface ApplicationSearch {
  q?: string
  status?: LoanStatus
  page?: number
  pageSize?: number
}

export const applicationsQueryOptions = (search: ApplicationSearch) =>
  queryOptions({
    queryKey: [...loanKeys.list, search] as const,
    queryFn: () => los.listApplications(search),
    placeholderData: keepPreviousData,
  })

export const applicationQueryOptions = (id: string) =>
  queryOptions({
    queryKey: loanKeys.application(id),
    queryFn: () => los.getApplication(id),
    refetchInterval: (query) => {
      const stage = query.state.data?.stage
      return stage && POLL_STAGES.includes(stage) ? 2000 : false
    },
  })

/** Show a fresh application everywhere: its own screen, the list and the dashboard */
function publish(queryClient: QueryClient, app: Application) {
  queryClient.setQueryData(loanKeys.application(app.id), app)
  void queryClient.invalidateQueries({ queryKey: loanKeys.list })
  void queryClient.invalidateQueries({ queryKey: loanKeys.summary })
}

/**
 * Runs a step (verify the code, choose the down payment…) and shows its result. A refresh that
 * was already on its way is dropped, so it can't put the old step back on screen.
 */
export function useLoanAction() {
  const queryClient = useQueryClient()
  return useCallback(
    async (call: () => Promise<Application>) => {
      const app = await call()
      await queryClient.cancelQueries({ queryKey: loanKeys.application(app.id) })
      publish(queryClient, app)
      return app
    },
    [queryClient],
  )
}

/** The LOS calls the screens make */
export const loansApi = los

const lendingBankSchema = z.object({ id: z.string(), code: z.string(), name: z.string() })
export type LendingBank = z.infer<typeof lendingBankSchema>

/**
 * The banks LOS offers loans through: real data, through our backend (LOS can't be called from
 * the browser). The rest of the flow still runs on the sample LOS.
 */
export const lendingBanksQueryOptions = queryOptions({
  queryKey: loanKeys.banks,
  queryFn: ({ signal }) => api.get('/lending/banks', z.array(lendingBankSchema), { signal }),
  staleTime: 10 * 60_000,
})
