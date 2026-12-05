import {
  keepPreviousData,
  queryOptions,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import { useCallback } from 'react'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import { LENDING_SETTLEMENT_RANGES } from './labels'
import { applicationsApi } from './applications-api'
import { sampleLos, type ApplicationFilters } from './sample-los'
import type { Application, SettlementRange, SettlementState, Stage } from './types'

/**
 * Applications are saved by our backend (the Plus Gateway's steps are simulated there for now).
 * The product catalogue and price quotes still come from the sample engine. The sample engine
 * stays for its tests and as the reference for the demo rules.
 */
const los = { ...sampleLos, ...applicationsApi }

/** True while the screens show sample data rather than real data */
export const LOANS_USE_SAMPLE_DATA = false

/**
 * Steps the backend doesn't have yet. The screens hide their buttons: resending the code,
 * changing the down payment option, a new QR, the demo's failed payments, and settling.
 */
export const LOAN_STEPS = {
  resendOtp: false,
  changeDownPayment: false,
  newQr: false,
  failedPayments: false,
  settle: false,
} as const

export const loanKeys = {
  all: ['loans'] as const,
  summary: ['loans', 'summary'] as const,
  catalog: ['loans', 'catalog'] as const,
  banks: ['loans', 'banks'] as const,
  list: ['loans', 'applications'] as const,
  settlements: ['loans', 'settlements'] as const,
  emiSales: ['loans', 'emi-sales'] as const,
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

export interface LoanSettlementSearch {
  range?: SettlementRange
  /** A bank's LOS code */
  bank?: string
  state?: SettlementState
  page?: number
  pageSize?: number
}

/** Approved loans in the period: what the banks pay out to the stores */
export const loanSettlementsQueryOptions = (search: LoanSettlementSearch) =>
  queryOptions({
    queryKey: [...loanKeys.settlements, search] as const,
    queryFn: () => los.listSettlements(search),
    placeholderData: keepPreviousData,
  })

/** Search, status and the demo report's filters (category, brand, product, EMIs, bank) */
export type ApplicationSearch = ApplicationFilters

/** Booked loans and EMI sales in each settlement period (Today … Last 30 Days) */
export const emiSalesQueryOptions = queryOptions({
  queryKey: loanKeys.emiSales,
  queryFn: () => los.emiSales(LENDING_SETTLEMENT_RANGES.map((r) => r.value)),
})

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
  void queryClient.invalidateQueries({ queryKey: loanKeys.settlements })
  void queryClient.invalidateQueries({ queryKey: loanKeys.emiSales })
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
 * Banks LOS lists that aren't OneBNPL partner banks, by the code LOS sends: never offered.
 * NIC Asia Bank (NICANPKA) is in LOS UAT's list but isn't a partner.
 */
export const NOT_PARTNER_BANK_CODES: ReadonlySet<string> = new Set(['NICANPKA'])

/**
 * The banks LOS offers loans through: the one real call, through our backend (LOS can't be
 * called from the browser). Everything else runs on the sample LOS.
 */
export const lendingBanksQueryOptions = queryOptions({
  queryKey: loanKeys.banks,
  queryFn: async ({ signal }) =>
    (await api.get('/lending/banks', z.array(lendingBankSchema), { signal })).filter(
      (b) => !NOT_PARTNER_BANK_CODES.has(b.code.toUpperCase()),
    ),
  staleTime: 10 * 60_000,
})

/** An IMEI is 15 digits */
export const IMEI_PATTERN = /^\d{15}$/

/**
 * Checks the handset's IMEI before the down payment. For now it only waits a moment and says yes;
 * later it calls our backend, which asks the verification API.
 */
export async function verifyImei(imei: string): Promise<{ valid: boolean; message?: string }> {
  if (!IMEI_PATTERN.test(imei)) return { valid: false, message: 'Enter the 15-digit IMEI number.' }
  await new Promise((resolve) => setTimeout(resolve, 600))
  return { valid: true }
}
