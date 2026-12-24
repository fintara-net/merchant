import { z } from 'zod'
import { api, ApiError } from '@/lib/api-client'
import { saveFile } from '@/lib/save-file'
import { hasPendingRevisedOffer } from './format'
import { REVISED_OFFER_LABEL, stageLabelOf, stageRef, statusOf } from './labels'
import { withDisplayName } from './bank-names'
import { LosError } from './catalog'
import type {
  Application,
  ApplicationList,
  ApplicationListItem,
  DeviceLabel,
  DeviceWaiver,
  DownPaymentMode,
  EmiSales,
  LoanSettlement,
  LoanSettlementList,
  LoanStatus,
  LoanSummary,
  NewApplication,
  NewVccSale,
  PaymentMethod,
  SettlementRange,
  SettlementState,
  Stage,
} from './types'

/**
 * Loan applications through our backend, which saves them. The steps that belong to the Plus
 * Gateway (the code, the bank's decision, the QR, booking) are simulated there for now. The
 * responses get the labels the screens show (stage, status, reference).
 */

/** What the application list can be narrowed by, as in the demo's report */
export interface ApplicationFilters {
  q?: string
  status?: LoanStatus
  category?: string
  brand?: string
  productId?: string
  tenure?: number
  bankId?: string
  /** Started on or after this day, YYYY-MM-DD in Nepal Time */
  from?: string
  /** Started on or before this day, YYYY-MM-DD in Nepal Time */
  to?: string
  /** Only loans sold without the IMEI */
  withoutImei?: boolean
  /** Only EMI loans, or only VCC sales */
  method?: PaymentMethod
  /** Only loans sold at this branch's outlets, or this outlet (within what the user sees) */
  branchId?: string
  outletId?: string
  page?: number
  pageSize?: number
}

const outletRefSchema = z
  .object({
    id: z.string(),
    name: z.string(),
    branchId: z.string().nullable(),
    branchName: z.string().nullable(),
  })
  .nullable()
  .optional()

const STAGES = [
  'OTP_SENT',
  'BANK_REVIEW',
  'PRE_APPROVED',
  'DOWN_PAYMENT_PENDING',
  'CASH_PENDING',
  'BOOKING',
  'BOOKED',
  'REJECTED',
  'CANCELLED',
] as const satisfies readonly Stage[]
const DEVICE_LABELS = ['IMEI Number', 'Serial Number'] as const satisfies readonly DeviceLabel[]
const MODES = ['QR', 'CASH_AND_QR', 'CASH'] as const satisfies readonly DownPaymentMode[]
const CLOSE_REASONS = [
  'BANK_REJECTED',
  'CANCELLED_BY_STORE',
  'EDITED_BY_STORE',
  'OTP_ATTEMPTS',
  'BOOKING_FAILED',
] as const

const methodSchema = z.enum(['LOAN', 'VCC']).default('LOAN')

const bankSchema = z
  .object({
    id: z.string(),
    code: z.string(),
    name: z.string(),
    shortName: z.string(),
  })
  .transform(withDisplayName)

const applicationSchema = z.object({
  id: z.string(),
  reference: z.string(),
  paymentMethod: methodSchema,
  stage: z.enum(STAGES),
  closeReason: z.enum(CLOSE_REASONS).nullable(),
  closeReasonText: z.string().nullable(),
  createdAt: z.string(),
  updatedAt: z.string(),
  serverTime: z.string(),
  eligibilityNo: z.string().nullable(),
  store: z.object({ id: z.string(), code: z.string(), name: z.string() }),
  outlet: outletRefSchema,
  product: z.object({
    id: z.string(),
    name: z.string(),
    deviceLabel: z.enum(DEVICE_LABELS),
    deviceLockEnabled: z.boolean(),
  }),
  bank: bankSchema,
  customer: z.object({
    accountName: z.string(),
    accountNoMasked: z.string(),
    mobileMasked: z.string(),
  }),
  plan: z.object({
    tenure: z.number(),
    loanPaisa: z.number(),
    downPaymentPaisa: z.number(),
    emiPaisa: z.number(),
    lastEmiPaisa: z.number(),
    discountPaisa: z.number(),
    mrpPaisa: z.number(),
    financeBps: z.number(),
  }),
  instalments: z.array(z.object({ seq: z.number(), dueDate: z.string(), amountPaisa: z.number() })),
  otp: z
    .object({
      length: z.number(),
      sentAt: z.string(),
      resendAvailableAt: z.string(),
      resendsLeft: z.number(),
      attemptsLeft: z.number(),
      expiresAt: z.string(),
      sentTo: z.string(),
    })
    .nullable(),
  consent: z.object({ text: z.string(), givenAt: z.string().nullable() }),
  offer: z
    .object({
      loanOfferRef: z.string(),
      preApprovalNo: z.string().nullable(),
      expiresAt: z.string().nullable(),
      decidedAt: z.string().nullable(),
      eligibleLoanPaisa: z.number().nullable(),
      revisedAcceptedAt: z.string().nullable(),
    })
    .nullable(),
  downPayment: z
    .object({
      mode: z.enum(MODES),
      cashPaisa: z.number(),
      qrPaisa: z.number(),
      qrPaidAt: z.string().nullable(),
      cashReceiptNo: z.string().nullable(),
      cashConfirmedAt: z.string().nullable(),
    })
    .nullable(),
  qr: z
    .object({
      qrRef: z.string(),
      payload: z.string(),
      purpose: z.enum(['DOWN_PAYMENT', 'ACCOUNT_VERIFICATION', 'FULL_PAYMENT']),
      amountPaisa: z.number(),
      status: z.enum(['WAITING', 'SCANNED', 'PAID', 'FAILED', 'EXPIRED', 'CANCELLED']),
      expiresAt: z.string(),
      paidAt: z.string().nullable(),
    })
    .nullable(),
  booking: z
    .object({
      loanAccountNo: z.string().nullable(),
      bookedAt: z.string().nullable(),
      deliveryInvoiceNo: z.string().nullable(),
    })
    .nullable(),
  device: z.object({ imei: z.string(), label: z.enum(DEVICE_LABELS) }).nullable(),
  deviceWaiver: z
    .object({ agreedAt: z.string(), agreedBy: z.string(), text: z.string() })
    .nullable(),
  settlement: z
    .object({
      settledAt: z.string(),
      settledBy: z.string(),
      doiFileName: z.string(),
      billFileName: z.string(),
    })
    .nullable(),
  rules: z.object({
    minQrPaisa: z.number(),
    verifyPaisa: z.number(),
    qrExpirySec: z.number(),
    otpLength: z.number(),
  }),
})

const listItemSchema = z.object({
  id: z.string(),
  reference: z.string(),
  paymentMethod: methodSchema,
  createdAt: z.string(),
  stage: z.enum(STAGES),
  revisedOfferPending: z.boolean(),
  storeName: z.string(),
  outlet: outletRefSchema,
  productName: z.string(),
  bank: bankSchema,
  accountName: z.string(),
  mobileMasked: z.string(),
  soldWithoutImei: z.boolean(),
  tenure: z.number(),
  emiPaisa: z.number(),
  loanPaisa: z.number(),
  mrpPaisa: z.number(),
  loanOfferRef: z.string().nullable(),
  productId: z.string(),
  categoryName: z.string(),
  brand: z.string(),
  eligibilityNo: z.string().nullable(),
  preApprovalNo: z.string().nullable(),
  deliveryInvoiceNo: z.string().nullable(),
  settledAt: z.string().nullable(),
})

const listSchema = z.object({
  items: z.array(listItemSchema),
  total: z.number(),
  counts: z.object({
    all: z.number(),
    draft: z.number(),
    preApproved: z.number(),
    approved: z.number(),
  }),
  page: z.number(),
  pageSize: z.number(),
})

const settlementListSchema = z.object({
  items: z.array(
    z.object({
      loan: listItemSchema,
      approvedAt: z.string(),
      loanAccountNo: z.string().nullable(),
      downPaymentPaisa: z.number(),
      qrPaisa: z.number(),
      serviceFeePaisa: z.number(),
      vatPaisa: z.number(),
      settlementPaisa: z.number(),
      settlementState: z.enum(['PENDING', 'SETTLED']),
      doiFileName: z.string().nullable(),
      billFileName: z.string().nullable(),
    }),
  ),
  total: z.number(),
  totalLoanPaisa: z.number(),
  totalSettlementPaisa: z.number(),
  page: z.number(),
  pageSize: z.number(),
})

const statsSchema = z.object({
  started: z.number(),
  inProgress: z.number(),
  booked: z.number(),
  rejected: z.number(),
  cancelled: z.number(),
  bookedLoanPaisa: z.number(),
  bookedSalesPaisa: z.number(),
})

const summarySchema = z.object({
  today: statsSchema,
  settlementDue: z.object({
    count: z.number(),
    loanPaisa: z.number(),
    settlementPaisa: z.number(),
    oldestBookedAt: z.string().nullable(),
  }),
  recent: z.array(listItemSchema),
  emiSales: z.array(z.object({ range: z.string(), count: z.number(), salesPaisa: z.number() })),
})

// ── From the server's shapes to the screens' ───────────────

function applicationOf(s: z.infer<typeof applicationSchema>): Application {
  const app: Application = {
    ...s,
    stageLabel: stageLabelOf(s.stage, s.paymentMethod),
    status: statusOf(s),
    bankMessage: null,
    plan: { ...s.plan, serviceFeePaisa: null },
    qr: s.qr && { ...s.qr, scannedAt: null, failureReason: null, failureText: null },
  }
  if (hasPendingRevisedOffer(app)) app.stageLabel = REVISED_OFFER_LABEL
  return app
}

function listItemOf(s: z.infer<typeof listItemSchema>): ApplicationListItem {
  const { revisedOfferPending, ...item } = s
  return {
    ...item,
    stageLabel: revisedOfferPending ? REVISED_OFFER_LABEL : stageLabelOf(s.stage, s.paymentMethod),
    status: statusOf({ stage: s.stage, settlement: s.settledAt }),
    ref: stageRef(s),
  }
}

/** The backend's errors as LosError, which the screens read */
async function call<T>(work: () => Promise<T>): Promise<T> {
  try {
    return await work()
  } catch (error) {
    if (!(error instanceof ApiError)) throw error
    const fields = (error.body as { errors?: Record<string, string> } | undefined)?.errors ?? {}
    // A step screen shows only the message, so it carries the field's own words
    throw new LosError(error.status, Object.values(fields)[0] ?? error.message, 'API', fields)
  }
}

const notYet = (): Promise<Application> =>
  Promise.reject(new LosError(501, 'This step isn’t available yet.', 'NOT_AVAILABLE'))

const path = (id: string, step = '') => `/lending/applications/${id}${step}`

export const applicationsApi = {
  createApplication: (input: NewApplication) =>
    call(async () =>
      applicationOf(
        await api.post('/lending/applications', applicationSchema, {
          body: {
            productId: input.productId,
            tenure: input.tenure,
            bankId: input.bankId,
            accountNumber: input.accountNumber,
            accountName: input.accountName,
            mobile: input.mobile,
            discountPaisa: input.discountPaisa ?? null,
            outletId: input.outletId ?? null,
          },
        }),
      ),
    ),

  /** A sale by VCC: the down payment QR at the chosen bank is made straight away */
  startVccSale: (input: NewVccSale) =>
    call(async () =>
      applicationOf(
        await api.post('/lending/applications/vcc', applicationSchema, {
          body: {
            productId: input.productId,
            tenure: input.tenure,
            bankId: input.bankId,
            discountPaisa: input.discountPaisa ?? null,
            outletId: input.outletId ?? null,
          },
        }),
      ),
    ),

  getApplication: (id: string) =>
    call(async () => applicationOf(await api.get(path(id), applicationSchema))),

  verifyOtp: (id: string, code: string) =>
    call(async () =>
      applicationOf(await api.post(path(id, '/otp/verify'), applicationSchema, { body: { code } })),
    ),

  acceptRevisedOffer: (id: string) =>
    call(async () =>
      applicationOf(await api.post(path(id, '/revised-offer/accept'), applicationSchema)),
    ),

  chooseDownPayment: (
    id: string,
    mode: DownPaymentMode,
    cashPaisa?: number,
    device?: { label: DeviceLabel; value: string } | null,
    waiver?: DeviceWaiver | null,
  ) =>
    call(async () =>
      applicationOf(
        await api.post(path(id, '/down-payment'), applicationSchema, {
          body: {
            mode,
            cashPaisa: cashPaisa ?? null,
            device: device?.value ? { value: device.value } : null,
            // Who agreed and when are taken from the signed-in user on the server
            waiver: waiver ? { text: waiver.text } : null,
          },
        }),
      ),
    ),

  /** Asks the bank whether the customer paid the QR; books the loan if so */
  checkPayment: (id: string) =>
    call(async () =>
      applicationOf(
        await api.post(path(id, '/complete'), applicationSchema, {
          body: { cashReceiptNo: null },
        }),
      ),
    ),

  confirmCash: (id: string, receiptNo: string) =>
    call(async () =>
      applicationOf(
        await api.post(path(id, '/complete'), applicationSchema, {
          body: { cashReceiptNo: receiptNo },
        }),
      ),
    ),

  cancel: (id: string, reason: 'CANCELLED_BY_STORE' | 'EDITED_BY_STORE' = 'CANCELLED_BY_STORE') =>
    call(async () =>
      applicationOf(await api.post(path(id, '/cancel'), applicationSchema, { body: { reason } })),
    ),

  /** Settles a booked loan with the signed Delivery Order Invoice and the VAT bill */
  settle: (id: string, files: { doi: File; bill: File }) =>
    call(async () => {
      const form = new FormData()
      form.append('doi', files.doi)
      form.append('bill', files.bill)
      return applicationOf(await api.post(path(id, '/settle'), applicationSchema, { body: form }))
    }),

  /** Saves a settled loan's document (signed in: these are never public) */
  downloadDocument: (id: string, kind: 'doi' | 'vat-bill', fallbackName: string) =>
    call(async () => {
      const file = await api.download(path(id, `/documents/${kind}`))
      saveFile(file.blob, file.fileName ?? fallbackName)
    }),

  // Not on the backend yet: the screens hide these (see LOAN_STEPS)
  resendOtp: (_id: string) => notYet(),
  changeDownPayment: (_id: string) => notYet(),
  newQr: (_id: string) => notYet(),

  listApplications: (filters: ApplicationFilters): Promise<ApplicationList> =>
    call(async () => {
      const list = await api.get('/lending/applications', listSchema, {
        query: {
          q: filters.q,
          status: filters.status,
          category: filters.category,
          brand: filters.brand,
          productId: filters.productId,
          tenure: filters.tenure,
          bankId: filters.bankId,
          from: filters.from,
          to: filters.to,
          withoutImei: filters.withoutImei,
          method: filters.method,
          branchId: filters.branchId,
          outletId: filters.outletId,
          page: filters.page,
          pageSize: filters.pageSize,
        },
      })
      return {
        items: list.items.map(listItemOf),
        total: list.total,
        counts: {
          ALL: list.counts.all,
          DRAFT: list.counts.draft,
          PRE_APPROVED: list.counts.preApproved,
          APPROVED: list.counts.approved,
        },
        page: list.page,
        pageSize: list.pageSize,
      }
    }),

  listSettlements: (params: {
    range?: SettlementRange
    bank?: string
    state?: SettlementState
    method?: PaymentMethod
    branchId?: string
    outletId?: string
    page?: number
    pageSize?: number
  }): Promise<LoanSettlementList> =>
    call(async () => {
      const list = await api.get('/lending/applications/settlements', settlementListSchema, {
        query: params,
      })
      return {
        ...list,
        items: list.items.map(({ loan, ...money }): LoanSettlement => ({
          ...listItemOf(loan),
          ...money,
        })),
      }
    }),

  emiSales: (
    ranges: readonly SettlementRange[],
    place: { branchId?: string; outletId?: string; method?: PaymentMethod } = {},
  ): Promise<EmiSales[]> =>
    call(async () => {
      const summary = await api.get('/lending/applications/summary', summarySchema, {
        query: { branchId: place.branchId, outletId: place.outletId, method: place.method },
      })
      return ranges.map((range) => {
        const found = summary.emiSales.find((s) => s.range === range)
        return { range, count: found?.count ?? 0, salesPaisa: found?.salesPaisa ?? 0 }
      })
    }),

  summary: (
    place: { branchId?: string; outletId?: string; method?: PaymentMethod } = {},
  ): Promise<LoanSummary> =>
    call(async () => {
      const summary = await api.get('/lending/applications/summary', summarySchema, {
        query: { branchId: place.branchId, outletId: place.outletId, method: place.method },
      })
      return {
        today: summary.today,
        settlementDue: summary.settlementDue,
        recent: summary.recent.map(listItemOf),
      }
    }),
}
