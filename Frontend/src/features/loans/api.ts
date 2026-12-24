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
import { applicationsApi, type ApplicationFilters } from './applications-api'
import { withDisplayName } from './bank-names'
import { loanCatalog } from './catalog'
import type { Application, PaymentMethod, SettlementRange, SettlementState, Stage } from './types'

/** Applications are saved by our backend; the catalogue is built from Products */
const los = { ...loanCatalog, ...applicationsApi }

/**
 * Steps the backend doesn't have yet. The screens hide their buttons: resending the code,
 * changing the down payment option and a new QR.
 */
export const LOAN_STEPS = {
  resendOtp: false,
  changeDownPayment: false,
  newQr: false,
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

/** While the QR is shown the screen refreshes itself; each refresh asks the bank whether it was paid */
const POLL_STAGES: readonly Stage[] = ['DOWN_PAYMENT_PENDING']
const POLL_MS = 3000

/**
 * The server books a sale when it sees the payment, with nobody pressing anything, so the lists and
 * figures refresh themselves: every 30 seconds while on screen, and on coming back to the tab.
 */
const KEEP_FRESH = { refetchInterval: 30_000, refetchOnWindowFocus: true } as const

/** The lists and figures a sale shows in */
function refreshLists(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: loanKeys.list })
  void queryClient.invalidateQueries({ queryKey: loanKeys.summary })
  void queryClient.invalidateQueries({ queryKey: loanKeys.settlements })
  void queryClient.invalidateQueries({ queryKey: loanKeys.emiSales })
}

export const loanSummaryQueryOptions = (
  place: { branchId?: string; outletId?: string; method?: PaymentMethod } = {},
) =>
  queryOptions({
    queryKey: [...loanKeys.summary, place] as const,
    queryFn: () => los.summary(place),
    ...KEEP_FRESH,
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
  /** Only EMI loans, or only VCC sales */
  method?: PaymentMethod
  branchId?: string
  outletId?: string
  page?: number
  pageSize?: number
}

/** Approved loans in the period: what the banks pay out to the stores */
export const loanSettlementsQueryOptions = (search: LoanSettlementSearch) =>
  queryOptions({
    queryKey: [...loanKeys.settlements, search] as const,
    queryFn: () => los.listSettlements(search),
    placeholderData: keepPreviousData,
    ...KEEP_FRESH,
  })

/** Search, status and the demo report's filters (category, brand, product, EMIs, bank) */
export type ApplicationSearch = ApplicationFilters

/** Booked loans and EMI sales in each settlement period (Today … Last 30 Days) */
export const emiSalesQueryOptions = (
  place: { branchId?: string; outletId?: string; method?: PaymentMethod } = {},
) =>
  queryOptions({
    queryKey: [...loanKeys.emiSales, place] as const,
    queryFn: () =>
      los.emiSales(
        LENDING_SETTLEMENT_RANGES.map((r) => r.value),
        place,
      ),
    ...KEEP_FRESH,
  })

export const applicationsQueryOptions = (search: ApplicationSearch) =>
  queryOptions({
    queryKey: [...loanKeys.list, search] as const,
    queryFn: () => los.listApplications(search),
    placeholderData: keepPreviousData,
    ...KEEP_FRESH,
  })

export const applicationQueryOptions = (id: string) =>
  queryOptions({
    queryKey: loanKeys.application(id),
    queryFn: async ({ client }) => {
      const before = client.getQueryData<Application>(loanKeys.application(id))
      const app = await los.getApplication(id)
      // Paid while this screen waited: the lists show it as soon as they're opened
      if (before && before.stage !== app.stage) refreshLists(client)
      return app
    },
    refetchInterval: (query) => {
      const stage = query.state.data?.stage
      return stage && POLL_STAGES.includes(stage) ? POLL_MS : false
    },
  })

/** Show a fresh application everywhere: its own screen, the list and the dashboard */
function publish(queryClient: QueryClient, app: Application) {
  queryClient.setQueryData(loanKeys.application(app.id), app)
  refreshLists(queryClient)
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

const lendingBankSchema = z
  .object({ id: z.string(), code: z.string(), name: z.string() })
  .transform(withDisplayName)

/**
 * Banks LOS lists that aren't OneBNPL partner banks, by the code LOS sends: never offered.
 * NIC Asia Bank (NICANPKA) is in LOS UAT's list but isn't a partner.
 */
export const NOT_PARTNER_BANK_CODES: ReadonlySet<string> = new Set(['NICANPKA'])

/**
 * The banks LOS offers loans through, fetched by our backend (LOS can't be called from the
 * browser).
 */
export const lendingBanksQueryOptions = queryOptions({
  queryKey: loanKeys.banks,
  queryFn: async ({ signal }) =>
    (await api.get('/lending/banks', z.array(lendingBankSchema), { signal })).filter(
      (b) => !NOT_PARTNER_BANK_CODES.has(b.code.toUpperCase()),
    ),
  staleTime: 10 * 60_000,
})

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
