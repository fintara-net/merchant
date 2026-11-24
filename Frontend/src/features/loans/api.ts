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
import type { Application, LoanStatus, SettlementRange, SettlementState, Stage } from './types'

/**
 * Loans run on the sample LOS for now. To connect the real LOS API, swap `los` for a client
 * with the same functions; the screens don't change.
 */
const los = sampleLos

/** True while the screens show the sample LOS rather than real data */
export const LOANS_USE_SAMPLE_DATA = true

/**
 * The bank list always comes from the real LOS. Off: "Verify details" then runs the full demo
 * journey on the sample LOS (code on screen, bank decision, down payment options, QR or cash,
 * booking) with the bank picked, and no loan request reaches LOS or sends an SMS. On:
 * loan/request and loan/confirmation go to the real LOS through our backend (the Code sent and
 * Down payment pages). Off until the new gateway API is known.
 */
export const LOANS_USE_REAL_LOS = false

export const loanKeys = {
  all: ['loans'] as const,
  summary: ['loans', 'summary'] as const,
  catalog: ['loans', 'catalog'] as const,
  banks: ['loans', 'banks'] as const,
  list: ['loans', 'applications'] as const,
  settlements: ['loans', 'settlements'] as const,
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
  void queryClient.invalidateQueries({ queryKey: loanKeys.settlements })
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
/**
 * Banks LOS lists that aren't OneBNPL partner banks, by the code LOS sends: never offered.
 * NIC Asia Bank (NICANPKA) is in LOS UAT's list but isn't a partner.
 */
export const NOT_PARTNER_BANK_CODES: ReadonlySet<string> = new Set(['NICANPKA'])

export const lendingBanksQueryOptions = queryOptions({
  queryKey: loanKeys.banks,
  queryFn: async ({ signal }) =>
    (await api.get('/lending/banks', z.array(lendingBankSchema), { signal })).filter(
      (b) => !NOT_PARTNER_BANK_CODES.has(b.code.toUpperCase()),
    ),
  staleTime: 10 * 60_000,
})

/** A loan request as our backend takes it: amounts in rupees, field names as on the form */
export interface LoanRequestInput {
  requestKey: string
  bankId: string
  accountNumber: string
  accountName: string
  mobile: string
  productName: string
  tenure: number
  mrp: number
  downPayment: number
  loanAmount: number
}

const loanRequestResultSchema = z.object({ referenceNumber: z.string() })

/**
 * Sends the loan request to LOS through our backend; LOS texts the customer a code. Sending the
 * same `requestKey` and details again returns the first answer without a second SMS.
 */
export function requestLoan(input: LoanRequestInput) {
  return api.post('/lending/loan-requests', loanRequestResultSchema, { body: input })
}

/**
 * A key for one attempt at a loan request. `crypto.randomUUID` needs https, and UAT runs on
 * plain http, so it's built from `getRandomValues`, which works on both.
 */
export function newRequestKey() {
  const b = crypto.getRandomValues(new Uint8Array(16))
  b[6] = ((b[6] ?? 0) & 0x0f) | 0x40
  b[8] = ((b[8] ?? 0) & 0x3f) | 0x80
  const hex = Array.from(b, (x) => x.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

const loanConfirmationSchema = z.object({
  referenceNumber: z.string(),
  /** Rupees: the down payment LOS asks the customer to pay */
  amount: z.number(),
  qrString: z.string(),
  /** Rupees: the down payment we planned, to spot a difference */
  plannedDownPayment: z.number(),
})
export type LoanConfirmation = z.infer<typeof loanConfirmationSchema>

/**
 * Confirms a loan request with the code the customer read out. LOS answers with the down payment
 * as a QR. Confirming again with the same code returns the same QR.
 */
export function confirmLoan(referenceNumber: string, code: string) {
  return api.post(
    `/lending/loan-requests/${encodeURIComponent(referenceNumber)}/confirmation`,
    loanConfirmationSchema,
    { body: { code } },
  )
}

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
